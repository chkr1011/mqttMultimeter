using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Tests.Services.Scripting;

[TestClass]
public sealed class JavaScriptEngineServiceTests
{
    static (JavaScriptEngineService Engine, ScriptSessionStore Store) CreateEngine(ScriptExecutionLimits? limits = null)
    {
        var store = new ScriptSessionStore();
        var engine = new JavaScriptEngineService(store, NullLogger<JavaScriptEngineService>.Instance, limits);
        return (engine, store);
    }

    [TestMethod]
    public async Task ExecuteWorkflowAsync_AutomatesConnectSubscribePublishAndWaitForMessage()
    {
        var (engine, store) = CreateEngine();
        var adapter = new Mock<IScriptClientAdapter>();

        adapter.SetupGet(a => a.IsConnected).Returns(true);
        adapter.SetupGet(a => a.ActiveConnectionName).Returns("Home Assistant");
        adapter.Setup(a => a.GetConnectionNames()).Returns(["Home Assistant", "Local Dev"]);
        adapter.Setup(a => a.ConnectAsync("Home Assistant", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ScriptConnectResult(true, "Home Assistant", "Success", null));
        adapter.Setup(a => a.SubscribeAsync("home/sensors/#", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ScriptSubscribeResult(true, "home/sensors/#", "GrantedQoS1", null));

        var replyTcs = new TaskCompletionSource<ScriptMqttMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        adapter.Setup(a => a.WaitForMessageAsync("home/sensors/reply", 3000, null, It.IsAny<CancellationToken>()))
            .Returns(replyTcs.Task);

        ScriptPublishRequest? capturedPublish = null;
        adapter.Setup(a => a.PublishAsync(It.IsAny<ScriptPublishRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ScriptPublishRequest, CancellationToken>((req, _) =>
            {
                capturedPublish = req;
                // Simulate immediate localhost broker response triggered by publish!
                replyTcs.TrySetResult(new ScriptMqttMessage
                {
                    Topic = "home/sensors/reply",
                    PayloadBytes = Encoding.UTF8.GetBytes("""{"status":"ok","temp":23.4}"""),
                    Qos = 1
                });
            })
            .ReturnsAsync(new ScriptPublishResult(true, "Success", null, 42));

        var streamedLogs = new List<string>();
        const string script = """
            await client.connect("Home Assistant");
            await client.subscribe("home/sensors/#", 1);

            const waiter = client.waitForMessage("home/sensors/reply", 3000);
            await client.publish(
                "home/sensors/cmd",
                { cmd: "read" },
                { qos: 1, retain: false, userProperties: { "x-trace": "abc" } }
            );

            const msg = await waiter;
            const parsed = msg.json();
            state.set("lastTemp", parsed.temp);
            console.log("Connected to", client.activeConnectionName, "temp=", parsed.temp);
            return parsed.status;
            """;

        var result = await engine.ExecuteWorkflowAsync(script, adapter.Object, streamedLogs.Add);

        Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
        Assert.AreEqual("ok", result.ReturnValue);
        Assert.AreEqual(23.4d, store.Get("lastTemp"));
        Assert.IsNotNull(capturedPublish);
        Assert.AreEqual("home/sensors/cmd", capturedPublish.Topic);
        Assert.AreEqual("application/json", capturedPublish.ContentType);
        Assert.AreEqual("""{"cmd":"read"}""", Encoding.UTF8.GetString(capturedPublish.PayloadBytes));
        Assert.AreEqual("abc", capturedPublish.UserProperties!["x-trace"]);
        Assert.IsGreaterThanOrEqualTo(1, streamedLogs.Count);
        StringAssert.Contains(streamedLogs[0], "Home Assistant");
    }

    [TestMethod]
    public async Task ExecuteWorkflowAsync_CancellationStopsPendingDelayImmediately()
    {
        var (engine, _) = CreateEngine();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));

        var result = await engine.ExecuteWorkflowAsync("await delay(10000); return 1;", cancellationToken: cts.Token);

        Assert.IsFalse(result.IsSuccess);
        Assert.IsTrue(result.IsCanceled);
    }

    [TestMethod]
    public void DecodePayload_UnpacksBinaryUint8ArrayViaDataView()
    {
        var (engine, _) = CreateEngine();
        var binaryTemplate = ScriptTemplateLibrary.All[1];

        // 0x089C = 2204 -> 22.04 °C, 0x1194 = 4500 -> 45.00 %RH, 0x5A = 90 %, 0x03 = online & heaterActive
        var message = new ScriptMqttMessage
        {
            Topic = "sensors/greenhouse-01/raw",
            PayloadBytes = Convert.FromHexString("9C0894115A03")
        };

        var result = engine.DecodePayload(binaryTemplate.Code, message);

        Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
        Assert.IsTrue(result.Handled);
        Assert.IsTrue(result.IsJson);

        using var doc = JsonDocument.Parse(result.FormattedText!);
        Assert.AreEqual(22.04, doc.RootElement.GetProperty("temperatureC").GetDouble(), 0.001);
        Assert.AreEqual(45.0, doc.RootElement.GetProperty("humidityPct").GetDouble(), 0.001);
        Assert.AreEqual(90, doc.RootElement.GetProperty("batteryPct").GetInt32());
        Assert.IsTrue(doc.RootElement.GetProperty("online").GetBoolean());
        Assert.IsTrue(doc.RootElement.GetProperty("heaterActive").GetBoolean());
    }

    [TestMethod]
    public void DecodePayload_SupportsNamedDecodeFunctionAndNullPassThrough()
    {
        var (engine, _) = CreateEngine();
        const string code = """
            function decode(msg) {
                if (msg.bytes.length < 2) {
                    return null;
                }
                return `len=${msg.bytes.length}`;
            }
            """;

        var skipped = engine.DecodePayload(code, new ScriptMqttMessage { PayloadBytes = [0x01] });
        Assert.IsTrue(skipped.IsSuccess);
        Assert.IsFalse(skipped.Handled);

        var handled = engine.DecodePayload(code, new ScriptMqttMessage { PayloadBytes = [0x01, 0x02, 0x03] });
        Assert.IsTrue(handled.IsSuccess);
        Assert.IsTrue(handled.Handled);
        Assert.AreEqual("len=3", handled.FormattedText);
    }

    [TestMethod]
    public void PreProcessPublish_MutatesEnvelopeAndSupportsCancellation()
    {
        var (engine, _) = CreateEngine();
        var enricherTemplate = ScriptTemplateLibrary.All[2];

        var outgoing = new ScriptMqttMessage
        {
            Topic = "telemetry/device-01",
            PayloadBytes = Encoding.UTF8.GetBytes("""{"temperature":20.5}""")
        };

        var result = engine.PreProcessPublish(enricherTemplate.Code, outgoing);

        Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
        Assert.IsFalse(result.IsCanceled);
        Assert.AreEqual("application/json", result.Message.ContentType);
        Assert.AreEqual("1", result.Message.UserProperties["x-sequence"]);

        using var doc = JsonDocument.Parse(result.Message.Payload);
        Assert.AreEqual(1, doc.RootElement.GetProperty("seq").GetInt32());
        Assert.AreEqual(20.5, doc.RootElement.GetProperty("temperature").GetDouble(), 0.001);

        var canceled = engine.PreProcessPublish("return { cancel: true };", outgoing);
        Assert.IsTrue(canceled.IsSuccess);
        Assert.IsTrue(canceled.IsCanceled);
    }

    [TestMethod]
    public async Task ExecuteAutoResponderAsync_MaintainsStateAndPreservesMqtt5CorrelationData()
    {
        var (engine, _) = CreateEngine();
        var responderTemplate = ScriptTemplateLibrary.All[3];
        var correlation = "corr-99"u8.ToArray();

        var firstCmd = new ScriptMqttMessage
        {
            Topic = "devices/switch-01/cmd",
            PayloadBytes = Encoding.UTF8.GetBytes("""{"action":"TOGGLE"}"""),
            ResponseTopic = "clients/tester/reply",
            CorrelationData = correlation
        };

        var res1 = await engine.ExecuteAutoResponderAsync(responderTemplate.Code, firstCmd);
        Assert.IsTrue(res1.IsSuccess, res1.ErrorMessage);
        Assert.HasCount(1, res1.Replies);
        Assert.AreEqual("clients/tester/reply", res1.Replies[0].Topic);
        CollectionAssert.AreEqual(correlation, res1.Replies[0].CorrelationData);
        StringAssert.Contains(Encoding.UTF8.GetString(res1.Replies[0].PayloadBytes), "\"power\":\"ON\"");

        var res2 = await engine.ExecuteAutoResponderAsync(responderTemplate.Code, firstCmd);
        Assert.IsTrue(res2.IsSuccess, res2.ErrorMessage);
        StringAssert.Contains(Encoding.UTF8.GetString(res2.Replies[0].PayloadBytes), "\"power\":\"OFF\"");
    }

    [TestMethod]
    public void Sandboxing_EnforcesStatementAndRecursionLimitsWithoutCrashing()
    {
        var limits = new ScriptExecutionLimits
        {
            MaxHookStatements = 500,
            MaxRecursionDepth = 16
        };
        var (engine, _) = CreateEngine(limits);
        var msg = new ScriptMqttMessage { Topic = "test", PayloadBytes = "hi"u8.ToArray() };

        var infiniteLoop = engine.DecodePayload("while (true) {}", msg);
        Assert.IsFalse(infiniteLoop.IsSuccess);
        Assert.IsNotNull(infiniteLoop.ErrorMessage);

        var deepRecursion = engine.DecodePayload("function f(n) { return f(n + 1); } return f(0);", msg);
        Assert.IsFalse(deepRecursion.IsSuccess);
        Assert.IsNotNull(deepRecursion.ErrorMessage);
    }
}
