using System;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.BrokerDashboard;

[TestClass]
public sealed class TrafficProfilerViewModelTests
{
    [TestMethod]
    public void FlushTick_ComputesRatesQosBreakdownAnomaliesAndTopTopics()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = new TrafficProfilerViewModel(mqtt, NullLogger.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);

        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "sensors/room1/temp",
            QualityOfServiceLevel = MqttQualityOfServiceLevel.AtMostOnce,
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes("21.5"))
        });

        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "sensors/room1/temp",
            QualityOfServiceLevel = MqttQualityOfServiceLevel.AtLeastOnce,
            Retain = true,
            Dup = true,
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes("22.0"))
        });

        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "bad//topic ",
            QualityOfServiceLevel = MqttQualityOfServiceLevel.ExactlyOnce,
            PayloadSegment = new ArraySegment<byte>(new byte[70_000])
        });

        // $SYS topic should be ignored by default.
        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "$SYS/broker/clients/connected",
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes("5"))
        });

        profiler.FlushTick(DateTimeOffset.UtcNow, elapsedSecondsOverride: 1.0);

        Assert.AreEqual(3, profiler.TotalMessages);
        Assert.AreEqual(1, profiler.DupFlagCount);
        Assert.AreEqual(1, profiler.LargePayloadCount);
        Assert.AreEqual(1, profiler.TopicSmellCount);
        Assert.IsTrue(profiler.HasAnomalies);

        Assert.AreEqual("3 msg/s", profiler.MessagesRateCard.FormattedValue);
        Assert.AreEqual("2", profiler.UniqueTopicsCard.FormattedValue);

        Assert.HasCount(2, profiler.TopTopics);
        Assert.AreEqual("sensors/room1/temp", profiler.TopTopics[0].Topic);
        Assert.AreEqual(2, profiler.TopTopics[0].MessageCount);
        Assert.HasCount(1, profiler.TopTopics[0].Points);

        // Selection must remain stable across subsequent live ticks even when ranking updates.
        var selected = profiler.TopTopics[1];
        profiler.SelectedTopic = selected;
        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "sensors/room1/temp",
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes("22.5"))
        });
        profiler.FlushTick(DateTimeOffset.UtcNow.AddSeconds(1), elapsedSecondsOverride: 1.0);

        Assert.AreSame(selected, profiler.SelectedTopic);

        profiler.Reset();
        Assert.AreEqual(0, profiler.TotalMessages);
        Assert.IsNull(profiler.SelectedTopic);
        Assert.IsEmpty(profiler.TopTopics);
        Assert.IsFalse(profiler.HasAnomalies);
    }

    [TestMethod]
    public void ConnectingToDifferentBroker_ResetsTrafficProfiler_WhileSameBrokerPreservesState()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = new TrafficProfilerViewModel(mqtt, NullLogger.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883");
        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "broker-a/telemetry",
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes("1"))
        });
        profiler.FlushTick(DateTimeOffset.UtcNow, elapsedSecondsOverride: 1.0);

        Assert.AreEqual(1, profiler.TotalMessages);
        Assert.HasCount(1, profiler.TopTopics);

        // Same broker reconnect preserves stats.
        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883");
        Assert.AreEqual(1, profiler.TotalMessages);
        Assert.HasCount(1, profiler.TopTopics);

        // Different broker resets stats and leaderboard.
        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-b:1883");
        Assert.AreEqual(0, profiler.TotalMessages);
        Assert.IsEmpty(profiler.TopTopics);
        Assert.IsFalse(profiler.MessagesRateCard.HasData);
    }
}
