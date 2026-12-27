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

    [TestMethod]
    public void TopicLimit_EvictsColdTopicsSoHotTopicsEnterLeaderboard_AndSupportsLimitIncrease()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = new TrafficProfilerViewModel(mqtt, NullLogger.Instance)
        {
            MaxTrackedTopics = 100
        };

        mqtt.ConnectMessageStream(bufferMs: 10);

        // Fill the cap with 100 low-volume topics (1 message each).
        var payload = new ArraySegment<byte>(Encoding.UTF8.GetBytes("x"));
        for (var i = 0; i < 100; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage
            {
                Topic = $"cold/topic/{i}",
                PayloadSegment = payload
            });
        }

        var t0 = DateTimeOffset.UtcNow;
        profiler.FlushTick(t0, elapsedSecondsOverride: 1.0);

        Assert.IsFalse(profiler.IsTopicLimitReached);
        Assert.AreEqual(0, profiler.EvictedTopicsCount);
        Assert.AreEqual(100, profiler.UniqueTopicsCard.LatestValue);

        // Now emit a high-volume topic after the cap is full, plus extra one-off noise topics.
        for (var i = 0; i < 50; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage
            {
                Topic = "hot/late-arrival",
                PayloadSegment = payload
            });
        }

        for (var i = 0; i < 20; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage
            {
                Topic = $"noise/topic/{i}",
                PayloadSegment = payload
            });
        }

        profiler.FlushTick(t0.AddSeconds(1), elapsedSecondsOverride: 1.0);

        Assert.IsTrue(profiler.IsTopicLimitReached);
        Assert.IsGreaterThan(0, profiler.EvictedTopicsCount);
        StringAssert.Contains(profiler.TopicLimitWarningText, "100");
        Assert.AreEqual(100, profiler.UniqueTopicsCard.LatestValue);
        Assert.AreEqual("hot/late-arrival", profiler.TopTopics[0].Topic);
        Assert.AreEqual(50, profiler.TopTopics[0].MessageCount);

        // Raising the topic cap clears the warning banner and allows additional topics without eviction.
        profiler.IncreaseTopicLimit();
        Assert.AreEqual(2_100, profiler.MaxTrackedTopics);
        Assert.IsFalse(profiler.IsTopicLimitReached);

        mqtt.EmitMessage(new MqttApplicationMessage
        {
            Topic = "extra/after-increase",
            PayloadSegment = payload
        });
        profiler.FlushTick(t0.AddSeconds(2), elapsedSecondsOverride: 1.0);

        Assert.IsFalse(profiler.IsTopicLimitReached);
        Assert.AreEqual(101, profiler.UniqueTopicsCard.LatestValue);
    }

    [TestMethod]
    public void TopicLimit_SlowSteadilyActiveTopicReplacesStaleOneOffTopics()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = new TrafficProfilerViewModel(mqtt, NullLogger.Instance)
        {
            MaxTrackedTopics = 100
        };

        mqtt.ConnectMessageStream(bufferMs: 10);

        var payload = new ArraySegment<byte>(Encoding.UTF8.GetBytes("x"));
        for (var i = 0; i < 100; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage
            {
                Topic = $"stale/{i}",
                PayloadSegment = payload
            });
        }

        var t0 = DateTimeOffset.UtcNow;
        profiler.FlushTick(t0, elapsedSecondsOverride: 1.0);

        // Emit 1 message per tick on a new topic across 3 ticks; it should evict a stale 1-message topic
        // on tick 2 and then climb to #1 on tick 3.
        for (var tick = 1; tick <= 3; tick++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage
            {
                Topic = "steady/sensor",
                PayloadSegment = payload
            });
            profiler.FlushTick(t0.AddSeconds(tick), elapsedSecondsOverride: 1.0);
        }

        Assert.IsTrue(profiler.IsTopicLimitReached);
        Assert.AreEqual("steady/sensor", profiler.TopTopics[0].Topic);
        Assert.AreEqual(3, profiler.TopTopics[0].MessageCount);
    }
}
