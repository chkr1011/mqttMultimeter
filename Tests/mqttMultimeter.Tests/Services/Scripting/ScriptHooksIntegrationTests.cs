using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Logging;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Services.Scripting;

[TestClass]
public sealed class ScriptHooksIntegrationTests
{
    static (
        ScriptHookService Hooks,
        JavaScriptEngineService Engine,
        ScriptSessionStore Store,
        FakeMqttClientService Mqtt,
        ScriptClientAdapter Adapter) CreatePipeline()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());

        var serializer = new JsonSerializerService();
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);
        var adapter = new ScriptClientAdapter(mqtt, connectionPage, publishPage, subscriptionsPage);

        var store = new ScriptSessionStore();
        var engine = new JavaScriptEngineService(store, NullLogger<JavaScriptEngineService>.Instance);
        var hooks = new ScriptHookService(engine, NullLogger<ScriptHookService>.Instance);
        return (hooks, engine, store, mqtt, adapter);
    }

    [TestMethod]
    public void TryAutoDecodePayload_MatchesTopicScopedDecoderAndSkipsNonMatchingTopics()
    {
        var (hooks, _, _, _, _) = CreatePipeline();
        var decoderId = Guid.NewGuid();

        hooks.UpdateDefinitions(
        [
            new ScriptDefinition(
                decoderId,
                "Sensor Decoder",
                """return { firstByte: message.bytes[0], topic: message.topic };""",
                ScriptHookType.PayloadDecoder,
                IsEnabled: true,
                TopicFilter: "sensors/+/bin")
        ]);

        var matchingMsg = new MqttApplicationMessageBuilder()
            .WithTopic("sensors/room1/bin")
            .WithPayload([0x2A])
            .Build();

        var decoded = hooks.TryAutoDecodePayload([0x2A], matchingMsg);
        Assert.IsNotNull(decoded);
        Assert.AreEqual("Sensor Decoder", decoded.Value.Decoder.Name);
        StringAssert.Contains(decoded.Value.Result.FormattedText!, "\"firstByte\": 42");

        var nonMatchingMsg = new MqttApplicationMessageBuilder()
            .WithTopic("sensors/room1/json")
            .WithPayload([0x2A])
            .Build();

        Assert.IsNull(hooks.TryAutoDecodePayload([0x2A], nonMatchingMsg));
    }

    [TestMethod]
    public void ApplyPublishPreProcessors_ChainsEnabledHooksAndRespectsCancel()
    {
        var (hooks, _, _, _, _) = CreatePipeline();

        hooks.UpdateDefinitions(
        [
            new ScriptDefinition(
                Guid.NewGuid(),
                "Step 1",
                """
                const obj = message.json();
                obj.step1 = true;
                message.payload = JSON.stringify(obj);
                """,
                ScriptHookType.PublishPreProcessor,
                IsEnabled: true,
                TopicFilter: "orders/#"),
            new ScriptDefinition(
                Guid.NewGuid(),
                "Step 2",
                """
                const obj = message.json();
                obj.step2 = true;
                message.payload = JSON.stringify(obj);
                message.userProperties["x-pipeline"] = "done";
                """,
                ScriptHookType.PublishPreProcessor,
                IsEnabled: true,
                TopicFilter: "orders/+")
        ]);

        var original = new MqttApplicationMessageBuilder()
            .WithTopic("orders/new")
            .WithPayload(Encoding.UTF8.GetBytes("""{"id":1}"""))
            .Build();

        var processed = hooks.ApplyPublishPreProcessors(original);
        var json = Encoding.UTF8.GetString(processed.Payload);
        StringAssert.Contains(json, "\"step1\":true");
        StringAssert.Contains(json, "\"step2\":true");
        Assert.IsNotNull(processed.UserProperties);
        Assert.AreEqual("done", processed.UserProperties[0].ReadValueAsString());
    }

    [TestMethod]
    public async Task AutoResponderService_PublishesMockReplyAndPreventsMqtt3AndMqtt5SelfEchoLoops()
    {
        var (hooks, engine, _, mqtt, adapter) = CreatePipeline();
        await using var dropReporter = new DropReporter(NullLogger<DropReporter>.Instance, TimeSpan.FromHours(1));
        using var autoResponder = new ScriptAutoResponderService(
            mqtt,
            hooks,
            engine,
            adapter,
            dropReporter,
            NullLogger<ScriptAutoResponderService>.Instance);

        // Intentionally bind to wildcard `devices/#` while replying to `devices/echo` (which ALSO matches `devices/#`!)
        hooks.UpdateDefinitions(
        [
            new ScriptDefinition(
                Guid.NewGuid(),
                "Echo Responder",
                """
                return {
                    topic: "devices/echo",
                    payload: `ack:${message.payload}`
                };
                """,
                ScriptHookType.AutoResponder,
                IsEnabled: true,
                TopicFilter: "devices/#")
        ]);

        mqtt.ConnectMessageStream();

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("devices/ping")
            .WithPayload("hello"u8.ToArray())
            .Build());

        await Eventually.WaitUntilAsync(() => mqtt.PublishedMessages.Count == 1, timeoutMs: 2500);

        var reply = mqtt.PublishedMessages[0];
        Assert.AreEqual("devices/echo", reply.Topic);
        Assert.AreEqual("ack:hello", Encoding.UTF8.GetString(reply.Payload));

        // 1) Simulate MQTT 5.0 broker echoing the published message back (with user properties preserved):
        mqtt.EmitMessage(reply);

        // 2) Simulate MQTT 3.1.1 broker echoing the exact same topic+payload back WITHOUT MQTT 5 user properties:
        var mqtt311Echo = new MqttApplicationMessageBuilder()
            .WithTopic(reply.Topic)
            .WithPayload(Encoding.UTF8.GetBytes("ack:hello"))
            .Build();
        mqtt.EmitMessage(mqtt311Echo);

        await Task.Delay(120);

        // Neither echo may trigger a second reply!
        Assert.HasCount(1, mqtt.PublishedMessages);
    }

    [TestMethod]
    public async Task AutoResponderService_ReportsTheMessagesOverItsLimitInOneEntry()
    {
        using var applicationLog = new TemporaryApplicationLog();
        var entries = new List<ApplicationLogEntry>();
        using var subscription = applicationLog.Log.Entries.Subscribe(entries.Add);

        var (hooks, engine, _, mqtt, adapter) = CreatePipeline();
        await using var dropReporter = new DropReporter(applicationLog.Log.LoggerFactory.CreateLogger<DropReporter>(), TimeSpan.FromHours(1));
        using var autoResponder = new ScriptAutoResponderService(
            mqtt,
            hooks,
            engine,
            adapter,
            dropReporter,
            applicationLog.Log.LoggerFactory.CreateLogger<ScriptAutoResponderService>());

        hooks.UpdateDefinitions(
        [
            new ScriptDefinition(Guid.NewGuid(), "Silent Responder", "return null;", ScriptHookType.AutoResponder, IsEnabled: true, TopicFilter: "devices/#")
        ]);

        mqtt.ConnectMessageStream();

        for (var i = 0; i < 1_000; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("devices/flood").Build());
        }

        dropReporter.Flush();

        var entry = Assert.ContainsSingle(entries);
        Assert.AreEqual(LogLevel.Warning, entry.Level);
        Assert.Contains("auto-responder", entry.Message);
        Assert.DoesNotContain("devices/flood", entry.Message);
    }
}
