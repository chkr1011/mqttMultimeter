using System;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using MQTTnet;

namespace mqttMultimeter.Tests.Pages.Inflight;

[TestClass]
public sealed class InflightCorrelationResolverTests
{
    static InflightPageItemViewModel CreateItem(
        long number,
        string topic,
        string? responseTopic = null,
        byte[]? correlationData = null,
        InflightMessageDirection direction = InflightMessageDirection.Received)
    {
        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(topic);

        if (!string.IsNullOrEmpty(responseTopic))
        {
            builder.WithResponseTopic(responseTopic);
        }

        if (correlationData is { Length: > 0 })
        {
            builder.WithCorrelationData(correlationData);
        }

        return InflightPageItemViewModelFactory.Create(builder.Build(), number, DateTime.UtcNow, direction);
    }

    [TestMethod]
    public void AreCorrelated_MatchesSharedCorrelationDataAndRejectsMismatch()
    {
        var corrA = Encoding.UTF8.GetBytes("req-100");
        var corrB = Encoding.UTF8.GetBytes("req-200");

        var request = CreateItem(1, "rpc/calc/req", "rpc/calc/res", corrA, InflightMessageDirection.Published);
        var responseMatch = CreateItem(2, "rpc/calc/res", null, corrA, InflightMessageDirection.Received);
        var responseMismatch = CreateItem(3, "rpc/calc/res", null, corrB, InflightMessageDirection.Received);

        Assert.IsTrue(InflightCorrelationResolver.AreCorrelated(request, responseMatch));
        Assert.IsTrue(InflightCorrelationResolver.AreCorrelated(responseMatch, request));
        Assert.IsFalse(InflightCorrelationResolver.AreCorrelated(request, responseMismatch));
        Assert.IsFalse(InflightCorrelationResolver.AreCorrelated(request, request));
    }

    [TestMethod]
    public void AreCorrelated_MatchesByResponseTopicWhenCorrelationDataIsAbsent()
    {
        var request = CreateItem(10, "cmd/device1", "cmd/device1/ack", null, InflightMessageDirection.Published);
        var earlierNoise = CreateItem(5, "cmd/device1/ack");
        var response = CreateItem(12, "cmd/device1/ack");

        Assert.IsFalse(InflightCorrelationResolver.AreCorrelated(request, earlierNoise));
        Assert.IsTrue(InflightCorrelationResolver.AreCorrelated(request, response));
        Assert.IsTrue(InflightCorrelationResolver.AreCorrelated(response, request));
    }

    [TestMethod]
    public void ResolveJumpTarget_SelectsResponseFromRequestAndRequestFromResponse()
    {
        var corr = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        var request = CreateItem(1, "service/req", "service/res", corr, InflightMessageDirection.Published);
        var response1 = CreateItem(2, "service/res", null, corr, InflightMessageDirection.Received);
        var response2 = CreateItem(3, "service/res", null, corr, InflightMessageDirection.Received);
        var all = new[] { request, response1, response2 };

        var fromRequest = InflightCorrelationResolver.FindCorrelatedItems(request, all);
        var (targetFromReq, labelFromReq) = InflightCorrelationResolver.ResolveJumpTarget(request, fromRequest);
        Assert.AreSame(response1, targetFromReq);
        Assert.AreEqual("Jump to Response", labelFromReq);

        var fromResponse = InflightCorrelationResolver.FindCorrelatedItems(response1, all);
        var (targetFromRes, labelFromRes) = InflightCorrelationResolver.ResolveJumpTarget(response1, fromResponse);
        Assert.AreSame(request, targetFromRes);
        Assert.AreEqual("Jump to Request", labelFromRes);
    }
}
