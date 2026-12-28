using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TrafficProfiler;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.TrafficProfiler;

[TestClass]
public sealed class TrafficProfilerPageViewModelTests
{
    static TrafficProfilerPageViewModel CreateSubject(FakeMqttClientService mqtt)
    {
        return new TrafficProfilerPageViewModel(mqtt, NullLogger<TrafficProfilerPageViewModel>.Instance);
    }

    [TestMethod]
    public void FlushTick_ComputesRatesQosBreakdownAnomaliesAndTopTopics()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = CreateSubject(mqtt);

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
        var profiler = CreateSubject(mqtt);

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
        var profiler = CreateSubject(mqtt);
        profiler.MaxTrackedTopics = 100;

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
        var profiler = CreateSubject(mqtt);
        profiler.MaxTrackedTopics = 100;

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

    [TestMethod]
    public async Task OutboundMessages_AreMeasuredInOutboundRateBandwidthAndDirectionBreakdown()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = CreateSubject(mqtt);

        mqtt.ConnectMessageStream(bufferMs: 10);

        var payload = new ArraySegment<byte>(new byte[256]);
        await mqtt.Publish(new MqttApplicationMessage { Topic = "commands/device1", PayloadSegment = payload }, default);
        await mqtt.Publish(new MqttApplicationMessage { Topic = "commands/device2", PayloadSegment = payload }, default);

        // $SYS outbound is ignored unless IncludeSysTopics is enabled.
        await mqtt.Publish(new MqttApplicationMessage { Topic = "$SYS/custom/probe", PayloadSegment = payload }, default);

        // Inbound message in the same tick.
        mqtt.EmitMessage(new MqttApplicationMessage { Topic = "telemetry/device1", PayloadSegment = payload });

        var t0 = DateTimeOffset.UtcNow;
        profiler.FlushTick(t0, elapsedSecondsOverride: 1.0);

        Assert.AreEqual(1, profiler.TotalInboundMessages);
        Assert.AreEqual(2, profiler.TotalOutboundMessages);
        Assert.AreEqual(3, profiler.TotalMessages);
        Assert.AreEqual("1 msg/s", profiler.MessagesRateCard.FormattedValue);
        Assert.AreEqual("2 msg/s", profiler.OutboundMessagesRateCard.FormattedValue);
        Assert.AreEqual("768 B", profiler.TotalBytesFormatted);
        Assert.AreEqual("768 B /s", profiler.BandwidthRateCard.FormattedValue);
        Assert.HasCount(2, profiler.DirectionDistributionSegments);
        Assert.AreEqual(1, profiler.DirectionDistributionSegments[0].Value);
        Assert.AreEqual(2, profiler.DirectionDistributionSegments[1].Value);

        // Paused profiler ignores outbound publications as well.
        profiler.IsPaused = true;
        await mqtt.Publish(new MqttApplicationMessage { Topic = "commands/paused", PayloadSegment = payload }, default);
        profiler.IsPaused = false;
        profiler.FlushTick(t0.AddSeconds(1), elapsedSecondsOverride: 1.0);

        Assert.AreEqual(2, profiler.TotalOutboundMessages);
        Assert.AreEqual("0 msg/s", profiler.OutboundMessagesRateCard.FormattedValue);

        profiler.Reset();
        Assert.AreEqual(0, profiler.TotalInboundMessages);
        Assert.AreEqual(0, profiler.TotalOutboundMessages);
        Assert.AreEqual(0, profiler.TotalMessages);
        Assert.IsFalse(profiler.OutboundMessagesRateCard.HasData);
    }

    [TestMethod]
    public async Task RateSpikes_HighlightGlobalInboundOutboundAndPerTopicSpikes()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = CreateSubject(mqtt);

        mqtt.ConnectMessageStream(bufferMs: 10);

        var payload = new ArraySegment<byte>(Encoding.UTF8.GetBytes("ok"));
        var t0 = DateTimeOffset.UtcNow;

        // Establish 5-tick baseline of 2 inbound msg/s and 2 outbound msg/s.
        for (var tick = 0; tick < 5; tick++)
        {
            for (var i = 0; i < 2; i++)
            {
                mqtt.EmitMessage(new MqttApplicationMessage { Topic = "sensors/steady", PayloadSegment = payload });
                await mqtt.Publish(new MqttApplicationMessage { Topic = "commands/steady", PayloadSegment = payload }, default);
            }

            profiler.FlushTick(t0.AddSeconds(tick), elapsedSecondsOverride: 1.0);
        }

        Assert.AreEqual(0, profiler.RateSpikeCount);
        Assert.IsFalse(profiler.IsRateSpikeActive);
        Assert.IsFalse(profiler.MessagesRateCard.IsAlertActive);
        Assert.IsFalse(profiler.OutboundMessagesRateCard.IsAlertActive);
        Assert.IsFalse(profiler.TopTopics[0].IsRateSpiking);

        // Sudden inbound spike on tick 6: 25 msg/s vs baseline 2 msg/s.
        for (var i = 0; i < 25; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage { Topic = "sensors/steady", PayloadSegment = payload });
        }

        profiler.FlushTick(t0.AddSeconds(5), elapsedSecondsOverride: 1.0);

        Assert.IsTrue(profiler.IsRateSpikeActive);
        Assert.IsTrue(profiler.HasRateSpikes);
        Assert.IsTrue(profiler.HasAnomalies);
        Assert.AreEqual(1, profiler.RateSpikeCount);
        Assert.IsTrue(profiler.MessagesRateCard.IsAlertActive);
        Assert.AreEqual("SPIKE", profiler.MessagesRateCard.AlertBadgeText);
        Assert.IsFalse(profiler.OutboundMessagesRateCard.IsAlertActive);
        Assert.IsTrue(profiler.TopTopics[0].IsRateSpiking);
        Assert.AreEqual(1, profiler.TopTopics[0].RateSpikeCount);
        Assert.IsNotNull(profiler.LastRateSpikeSummary);

        // Next tick returns to normal inbound, but triggers an outbound spike (20 msg/s vs baseline ~1.7).
        for (var i = 0; i < 2; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessage { Topic = "sensors/steady", PayloadSegment = payload });
        }

        for (var i = 0; i < 20; i++)
        {
            await mqtt.Publish(new MqttApplicationMessage { Topic = "commands/steady", PayloadSegment = payload }, default);
        }

        profiler.FlushTick(t0.AddSeconds(6), elapsedSecondsOverride: 1.0);

        Assert.IsFalse(profiler.MessagesRateCard.IsAlertActive);
        Assert.IsTrue(profiler.OutboundMessagesRateCard.IsAlertActive);
        Assert.IsFalse(profiler.TopTopics[0].IsRateSpiking);
        Assert.IsTrue(profiler.IsRateSpikeActive);
        Assert.AreEqual(2, profiler.RateSpikeCount);

        // Calm tick clears active alert state while preserving session spike counter.
        profiler.FlushTick(t0.AddSeconds(7), elapsedSecondsOverride: 1.0);

        Assert.IsFalse(profiler.IsRateSpikeActive);
        Assert.IsFalse(profiler.MessagesRateCard.IsAlertActive);
        Assert.IsFalse(profiler.OutboundMessagesRateCard.IsAlertActive);
        Assert.AreEqual(2, profiler.RateSpikeCount);
        Assert.IsTrue(profiler.HasAnomalies);

        profiler.Reset();
        Assert.AreEqual(0, profiler.RateSpikeCount);
        Assert.IsFalse(profiler.HasRateSpikes);
        Assert.IsFalse(profiler.IsRateSpikeActive);
        Assert.IsNull(profiler.LastRateSpikeSummary);
    }

    [TestMethod]
    public void InspectTopicActions_RaiseNavigationEventsWithTopicName()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = CreateSubject(mqtt);

        string? explorerTopic = null;
        string? inflightTopic = null;
        profiler.NavigateToTopicExplorerRequested += topic => explorerTopic = topic;
        profiler.NavigateToInflightRequested += topic => inflightTopic = topic;

        var topicVm = new TrafficProfilerTopicViewModel("factory/line1/temp");
        profiler.InspectTopicInExplorer(topicVm);
        profiler.InspectTopicInInflight(topicVm);

        Assert.AreEqual("factory/line1/temp", explorerTopic);
        Assert.AreEqual("factory/line1/temp", inflightTopic);

        // Null topic is safely ignored.
        explorerTopic = null;
        inflightTopic = null;
        profiler.InspectTopicInExplorer(null);
        profiler.InspectTopicInInflight(null);
        Assert.IsNull(explorerTopic);
        Assert.IsNull(inflightTopic);
    }

    [TestMethod]
    public void OpenTrafficTopicDetail_ExposesNavigationCommandsToTopicExplorerAndInflight()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var profiler = CreateSubject(mqtt);

        string? explorerTopic = null;
        string? inflightTopic = null;
        profiler.NavigateToTopicExplorerRequested += t => explorerTopic = t;
        profiler.NavigateToInflightRequested += t => inflightTopic = t;

        var topic = new TrafficProfilerTopicViewModel("devices/pump-1/pressure");
        profiler.OpenTrafficTopicDetail(topic);

        Assert.IsNotNull(profiler.ActiveDetail);
        Assert.IsTrue(profiler.ActiveDetail.CanInspectTopic);
        Assert.IsNotNull(profiler.ActiveDetail.InspectInTopicExplorerCommand);
        Assert.IsNotNull(profiler.ActiveDetail.InspectInInflightCommand);

        // Executing Topic Explorer navigation closes the overlay and raises the event.
        profiler.ActiveDetail.InspectInTopicExplorerCommand.Execute().Subscribe();
        Assert.AreEqual("devices/pump-1/pressure", explorerTopic);
        Assert.IsNull(profiler.ActiveDetail);

        // Re-open, detach into a standalone window, and navigate to Inflight without closing the detached chart.
        profiler.OpenTrafficTopicDetail(topic);
        var detail = profiler.ActiveDetail!;
        profiler.DetachDetail(detail);

        detail.InspectInInflightCommand!.Execute().Subscribe();
        Assert.AreEqual("devices/pump-1/pressure", inflightTopic);
        Assert.HasCount(1, profiler.DetachedDetails);
    }
}
