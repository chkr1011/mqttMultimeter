using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Pages.BrokerDashboard;

[TestClass]
public sealed class BrokerDashboardPageViewModelTests
{
    static MqttApplicationMessage CreateMessage(string topic, string payload) =>
        new()
        {
            Topic = topic,
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes(payload))
        };

    [TestMethod]
    public async Task ToggleSysSubscriptionAsync_SubscribesUnsubscribesAndManagesIsolation()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);

        await dashboard.ToggleSysSubscriptionAsync();

        Assert.IsTrue(dashboard.IsSysSubscribed);
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);
        Assert.HasCount(1, mqtt.SubscribedTopicFilters);
        Assert.AreEqual("$SYS/#", mqtt.SubscribedTopicFilters[0]);

        dashboard.IsolateSysTopics = false;
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);

        dashboard.IsolateSysTopics = true;
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);

        await dashboard.ToggleSysSubscriptionAsync();

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
        Assert.HasCount(1, mqtt.UnsubscribedTopicFilters);
        Assert.AreEqual("$SYS/#", mqtt.UnsubscribedTopicFilters[0]);
    }

    [TestMethod]
    public async Task IncomingSysMessages_UpdateKpiCardsRawTableAndIsolateFromInflightAndTopicExplorer()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);
        var inflight = new InflightPageViewModel(mqtt, new InflightPageItemExportService(), NullLogger<InflightPageViewModel>.Instance);
        var topicExplorer = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();

        mqtt.EmitMessage(CreateMessage("$SYS/broker/version", "mosquitto version 2.0.18"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/uptime", "3665 seconds"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "14"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "18"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/subscriptions/count", "42"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/1min", "125.5"));
        mqtt.EmitMessage(CreateMessage("devices/sensor-1/temp", "21.5"));

        await Eventually.WaitUntilAsync(() =>
            dashboard.TotalSysMessagesReceived == 6
            && inflight.Items.Count == 1
            && topicExplorer.HasNodes, timeoutMs: 2500);

        Assert.AreEqual("mosquitto version 2.0.18", dashboard.BrokerVersion);
        Assert.AreEqual("1h 1m 5s", dashboard.BrokerUptime);
        Assert.AreEqual("18", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.HasCount(2, dashboard.ClientsConnectedCard.Points);
        Assert.AreEqual("42", dashboard.SubscriptionsCard.FormattedValue);
        Assert.AreEqual("125.5 /min", dashboard.MessagesReceivedRateCard.FormattedValue);
        Assert.AreEqual(5, dashboard.TrackedTopicsCount);

        // Non-$SYS message reached Inflight & Topic Explorer while $SYS messages were isolated.
        Assert.HasCount(1, inflight.Items);
        Assert.AreEqual("devices/sensor-1/temp", inflight.Items[0].Topic);
        Assert.HasCount(1, topicExplorer.Nodes);
        Assert.AreEqual("devices", topicExplorer.Nodes[0].Name);

        dashboard.Clear();
        Assert.AreEqual(0, dashboard.TotalSysMessagesReceived);
        Assert.AreEqual(0, dashboard.TrackedTopicsCount);
        Assert.AreEqual("—", dashboard.BrokerVersion);
        Assert.IsFalse(dashboard.ClientsConnectedCard.HasData);
    }

    [TestMethod]
    public async Task MessageStreamDisconnected_ResetsSubscriptionAndIsolation()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();
        Assert.IsTrue(dashboard.IsSysSubscribed);
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);

        mqtt.DisconnectMessageStream();

        Assert.IsFalse(dashboard.IsConnected);
        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
    }

    [TestMethod]
    public async Task PinningCustomTopic_AndLoadWindowComparison_AndDetailOverlay_WorkEndToEnd()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();

        // Emit 1m/5m/15m load metrics + a custom numeric topic.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/1min", "240.5"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/5min", "210.0"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/15min", "195.2"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/connections/socket/count", "100"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/connections/socket/count", "105"));

        await Eventually.WaitUntilAsync(
            () => dashboard.TotalSysMessagesReceived == 5 &&
                  dashboard.RawMetrics.Any(r => r.Topic == "$SYS/broker/connections/socket/count"),
            timeoutMs: 2500);

        // Dynamic hiding: only the 1 standard card with data is visible.
        Assert.HasCount(1, dashboard.VisibleKpiCards);
        Assert.AreSame(dashboard.MessagesReceivedRateCard, dashboard.VisibleKpiCards[0]);
        Assert.AreEqual("5m 210 · 15m 195.2", dashboard.MessagesReceivedRateCard.ComparisonSummary);
        Assert.HasCount(1, dashboard.MessagesReceivedRateCard.SecondaryPoints);

        // Pin the custom raw metric and verify history is seeded immediately.
        var socketRow = dashboard.RawMetrics.First(r => r.Topic == "$SYS/broker/connections/socket/count");
        dashboard.TogglePinTopic(socketRow);

        Assert.IsTrue(socketRow.IsPinned);
        Assert.HasCount(2, dashboard.VisibleKpiCards);
        var pinnedCard = dashboard.VisibleKpiCards[1];
        Assert.IsTrue(pinnedCard.IsPinnedCustom);
        Assert.AreEqual("105", pinnedCard.FormattedValue);
        Assert.HasCount(2, pinnedCard.Points);

        // Open detail overlay, detach into a standalone window, and verify live refresh continues.
        dashboard.OpenCardDetail(pinnedCard);
        Assert.IsNotNull(dashboard.ActiveDetail);
        Assert.AreEqual("105", dashboard.ActiveDetail.LatestText);
        Assert.AreEqual(2, dashboard.ActiveDetail.SampleCount);

        SysMetricDetailViewModel? detachedDetail = null;
        dashboard.DetachDetailWindowRequested += d => detachedDetail = d;
        dashboard.DetachDetail(dashboard.ActiveDetail);

        Assert.IsNull(dashboard.ActiveDetail);
        Assert.IsNotNull(detachedDetail);
        Assert.IsTrue(detachedDetail.IsDetached);
        Assert.HasCount(1, dashboard.DetachedDetails);

        mqtt.EmitMessage(CreateMessage("$SYS/broker/connections/socket/count", "112"));
        await Eventually.WaitUntilAsync(() => detachedDetail.SampleCount == 3, timeoutMs: 2500);
        Assert.AreEqual("112", detachedDetail.LatestText);

        dashboard.RemoveDetachedDetail(detachedDetail);
        Assert.IsEmpty(dashboard.DetachedDetails);

        // Unpin removes the custom KPI card.
        dashboard.UnpinCard(pinnedCard);
        Assert.IsFalse(socketRow.IsPinned);
        Assert.HasCount(1, dashboard.VisibleKpiCards);
    }

    [TestMethod]
    public async Task DualLoadAndClientAliasTopics_DoNotMixIntoSameCardSeries()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();

        // Mosquitto publishes both load/messages/* and load/publish/* as well as clients/connected and clients/active.
        // Emit fallback before primary in the first batch to verify ordering independence.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/publish/received/1min", "200"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/1min", "1000"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/publish/sent/1min", "150"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/sent/1min", "800"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/active", "10"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "10"));

        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 6, timeoutMs: 2500);

        Assert.AreEqual("1,000 /min", dashboard.MessagesReceivedRateCard.FormattedValue);
        Assert.HasCount(1, dashboard.MessagesReceivedRateCard.Points);
        Assert.AreEqual("800 /min", dashboard.MessagesSentRateCard.FormattedValue);
        Assert.HasCount(1, dashboard.MessagesSentRateCard.Points);
        Assert.AreEqual("10", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.HasCount(1, dashboard.ClientsConnectedCard.Points);

        // Next interval: client count increases to 12 on both aliases; delta must remain +2 (not reset to ±0).
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/1min", "1100"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/publish/received/1min", "220"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "12"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/active", "12"));

        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 10, timeoutMs: 2500);

        Assert.AreEqual("1,100 /min", dashboard.MessagesReceivedRateCard.FormattedValue);
        Assert.HasCount(2, dashboard.MessagesReceivedRateCard.Points);
        Assert.AreEqual("+100", dashboard.MessagesReceivedRateCard.DeltaText);
        Assert.AreEqual("12", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.HasCount(2, dashboard.ClientsConnectedCard.Points);
        Assert.AreEqual("+2", dashboard.ClientsConnectedCard.DeltaText);

        // Both primary and fallback topics remain visible in the raw table.
        Assert.AreEqual(6, dashboard.TrackedTopicsCount);
    }

    [TestMethod]
    public async Task FallbackTopic_IsUsedWhenPrimaryNeverArrives_AndReplacedWhenPrimaryLaterAppears()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();

        // Only fallback topic arrives initially.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/publish/received/1min", "250"));
        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 1, timeoutMs: 2500);

        Assert.AreEqual("250 /min", dashboard.MessagesReceivedRateCard.FormattedValue);
        Assert.HasCount(1, dashboard.MessagesReceivedRateCard.Points);

        // Later the primary topic arrives: it takes over cleanly without keeping the fallback sample.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/load/messages/received/1min", "900"));
        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 2, timeoutMs: 2500);

        Assert.AreEqual("900 /min", dashboard.MessagesReceivedRateCard.FormattedValue);
        Assert.HasCount(1, dashboard.MessagesReceivedRateCard.Points);
        Assert.IsNull(dashboard.MessagesReceivedRateCard.DeltaText);
    }

    [TestMethod]
    public async Task ConnectingToDifferentBroker_ClearsPreviousBrokerState_WhileReconnectingSameBrokerPreservesIt()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883");
        await dashboard.ToggleSysSubscriptionAsync();

        mqtt.EmitMessage(CreateMessage("$SYS/broker/version", "Broker A 1.0"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "5000"));
        mqtt.EmitMessage(CreateMessage("$SYS/broker/only-on-a", "42"));

        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 3, timeoutMs: 2500);

        Assert.AreEqual("Broker A 1.0", dashboard.BrokerVersion);
        Assert.AreEqual("5,000", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.AreEqual(3, dashboard.TrackedTopicsCount);

        // Reconnecting to the same broker preserves collected history.
        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883");

        Assert.AreEqual("Broker A 1.0", dashboard.BrokerVersion);
        Assert.AreEqual("5,000", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.AreEqual(3, dashboard.TrackedTopicsCount);

        // Connecting to a different broker clears previous broker metrics, series, and raw topics.
        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-b:1883");

        Assert.AreEqual("—", dashboard.BrokerVersion);
        Assert.AreEqual("—", dashboard.BrokerUptime);
        Assert.AreEqual(0, dashboard.TotalSysMessagesReceived);
        Assert.AreEqual(0, dashboard.TrackedTopicsCount);
        Assert.IsFalse(dashboard.ClientsConnectedCard.HasData);
        Assert.IsEmpty(dashboard.ClientsConnectedCard.Points);

        // New broker values start a clean series with no delta against Broker A.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "3"));
        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 1, timeoutMs: 2500);

        Assert.AreEqual("3", dashboard.ClientsConnectedCard.FormattedValue);
        Assert.HasCount(1, dashboard.ClientsConnectedCard.Points);
        Assert.IsNull(dashboard.ClientsConnectedCard.DeltaText);
    }

    [TestMethod]
    public async Task ToggleSysSubscriptionAsync_WhenBrokerRefusesSubscription_KeepsSubscriptionOffAndShowsStatusMessage()
    {
        var mqtt = new FakeMqttClientService
        {
            IsConnected = true,
            SubscribeTopicFilterResultFactory = topic => new MqttClientSubscribeResult(
                1,
                [new MqttClientSubscribeResultItem(new MqttTopicFilter { Topic = topic }, MqttClientSubscribeResultCode.NotAuthorized)],
                "ACL denied $SYS/#",
                [])
        };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        var isSysSubscribedNotifications = 0;
        dashboard.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(BrokerDashboardPageViewModel.IsSysSubscribed))
            {
                isSysSubscribedNotifications++;
            }
        };

        await dashboard.ToggleSysSubscriptionAsync();

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
        Assert.AreEqual("Subscribe $SYS/#", dashboard.SubscribeButtonText);
        Assert.IsNotNull(dashboard.StatusMessage);
        StringAssert.Contains(dashboard.StatusMessage, "NotAuthorized");
        StringAssert.Contains(dashboard.StatusMessage, "ACL denied $SYS/#");
        Assert.AreEqual(1, isSysSubscribedNotifications);
    }

    [TestMethod]
    public async Task NormalDisconnect_UnsubscribesSysBeforeDisconnecting_SoPersistentSessionDoesNotResumeSys()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: false, clientId: "client-1");
        await dashboard.ToggleSysSubscriptionAsync();
        Assert.IsTrue(dashboard.IsSysSubscribed);
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);

        // Normal disconnect should unsubscribe $SYS/# before disconnecting.
        await mqtt.Disconnect();
        mqtt.DisconnectMessageStream();

        Assert.HasCount(1, mqtt.UnsubscribedTopicFilters);
        Assert.AreEqual("$SYS/#", mqtt.UnsubscribedTopicFilters[0]);
        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);

        // Reconnecting with a persistent session should keep $SYS/# unsubscribed.
        mqtt.IsConnected = true;
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: true, clientId: "client-1");

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
    }

    [TestMethod]
    public async Task UnexpectedDisconnect_RestoresSysSubscriptionAndIsolationWhenSessionIsPresent()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);
        var inflight = new InflightPageViewModel(mqtt, new InflightPageItemExportService(), NullLogger<InflightPageViewModel>.Instance);
        var topicExplorer = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: false, clientId: "client-1");
        await dashboard.ToggleSysSubscriptionAsync();
        Assert.IsTrue(dashboard.IsSysSubscribed);
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);

        // Simulate ungraceful disconnect (no Disconnect() / no UNSUBSCRIBE), then reconnect with SessionPresent = true.
        mqtt.DisconnectMessageStream();
        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: true, clientId: "client-1");

        Assert.IsTrue(dashboard.IsSysSubscribed);
        Assert.IsTrue(mqtt.IsSysTopicIsolationEnabled);

        // Resumed $SYS messages must go only to the dashboard and remain isolated from Inflight & Topic Explorer.
        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "7"));
        mqtt.EmitMessage(CreateMessage("sensors/temp", "20.5"));

        await Eventually.WaitUntilAsync(() =>
            dashboard.TotalSysMessagesReceived == 1
            && inflight.Items.Count == 1
            && topicExplorer.HasNodes, timeoutMs: 2500);

        Assert.HasCount(1, inflight.Items);
        Assert.AreEqual("sensors/temp", inflight.Items[0].Topic);
        Assert.HasCount(1, topicExplorer.Nodes);
        Assert.AreEqual("sensors", topicExplorer.Nodes[0].Name);

        // If the broker reports a clean session (IsSessionPresent = false), do not restore.
        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: false, clientId: "client-1");

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
    }

    [TestMethod]
    public async Task UnexpectedDisconnect_DoesNotRestoreSysSubscriptionForDifferentClientId()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: false, clientId: "client-1");
        await dashboard.ToggleSysSubscriptionAsync();

        mqtt.DisconnectMessageStream();
        mqtt.ConnectMessageStream(bufferMs: 10, brokerKey: "tcp://broker-a:1883", isSessionPresent: true, clientId: "client-2");

        Assert.IsFalse(dashboard.IsSysSubscribed);
        Assert.IsFalse(mqtt.IsSysTopicIsolationEnabled);
    }

    [TestMethod]
    public async Task HideEmptyCards_TogglesVisibilityOfDefaultCardsWithoutData()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10);
        await dashboard.ToggleSysSubscriptionAsync();

        mqtt.EmitMessage(CreateMessage("$SYS/broker/clients/connected", "5"));
        await Eventually.WaitUntilAsync(() => dashboard.TotalSysMessagesReceived == 1, timeoutMs: 2500);

        Assert.IsTrue(dashboard.HideEmptyCards);
        Assert.HasCount(1, dashboard.VisibleKpiCards);

        dashboard.HideEmptyCards = false;
        Assert.HasCount(8, dashboard.VisibleKpiCards);

        dashboard.HideEmptyCards = true;
        Assert.HasCount(1, dashboard.VisibleKpiCards);
    }

    [TestMethod]
    public void OpenTrafficTopicDetail_ExposesNavigationCommandsToTopicExplorerAndInflight()
    {
        var mqtt = new FakeMqttClientService { IsConnected = true };
        var dashboard = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);

        string? explorerTopic = null;
        string? inflightTopic = null;
        dashboard.NavigateToTopicExplorerRequested += t => explorerTopic = t;
        dashboard.NavigateToInflightRequested += t => inflightTopic = t;

        var topic = new TrafficProfilerTopicViewModel("devices/pump-1/pressure");
        dashboard.OpenTrafficTopicDetail(topic);

        Assert.IsNotNull(dashboard.ActiveDetail);
        Assert.IsTrue(dashboard.ActiveDetail.CanInspectTopic);
        Assert.IsNotNull(dashboard.ActiveDetail.InspectInTopicExplorerCommand);
        Assert.IsNotNull(dashboard.ActiveDetail.InspectInInflightCommand);

        // Executing Topic Explorer navigation closes the overlay and raises the event.
        dashboard.ActiveDetail.InspectInTopicExplorerCommand.Execute().Subscribe();
        Assert.AreEqual("devices/pump-1/pressure", explorerTopic);
        Assert.IsNull(dashboard.ActiveDetail);

        // Re-open, detach into a standalone window, and navigate to Inflight without closing the detached chart.
        dashboard.OpenTrafficTopicDetail(topic);
        var detail = dashboard.ActiveDetail!;
        dashboard.DetachDetail(detail);

        detail.InspectInInflightCommand!.Execute().Subscribe();
        Assert.AreEqual("devices/pump-1/pressure", inflightTopic);
        Assert.HasCount(1, dashboard.DetachedDetails);
    }
}
