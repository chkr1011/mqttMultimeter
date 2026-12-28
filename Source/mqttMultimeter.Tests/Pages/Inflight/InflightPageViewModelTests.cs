using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Pages.Inflight.Filtering;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Inflight;

[TestClass]
public sealed class InflightPageViewModelTests
{
    static (
        InflightPageViewModel Page,
        FakeMqttClientService Mqtt,
        SubscriptionsPageViewModel Subscriptions,
        InMemoryStateService State) CreateSubject(int maxUiItems = 100)
    {
        var mqtt = new FakeMqttClientService { MaxUiItems = maxUiItems };
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        var subscriptions = new SubscriptionsPageViewModel(mqtt, state);
        var page = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance,
            subscriptions,
            state);
        return (page, mqtt, subscriptions, state);
    }

    [TestMethod]
    public void StartStopRecording_TogglesRecordingFlag()
    {
        var (page, _, _, _) = CreateSubject();

        Assert.IsTrue(page.IsRecordingEnabled);
        page.StartStopRecording();
        Assert.IsFalse(page.IsRecordingEnabled);
        page.StartStopRecording();
        Assert.IsTrue(page.IsRecordingEnabled);
    }

    [TestMethod]
    public async Task ImportMessages_TrimsOldestItemsToMaxUiItems()
    {
        var (page, _, _, _) = CreateSubject(maxUiItems: 2);
        var messages = new List<InflightPageImportedMessage>();
        for (var i = 1; i <= 4; i++)
        {
            var msg = new MqttApplicationMessageBuilder().WithTopic($"topic/{i}").Build();
            messages.Add(new InflightPageImportedMessage(msg, DateTime.Now));
        }

        page.ImportMessages(messages);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);

        Assert.HasCount(2, page.Items);
        Assert.AreEqual("topic/3", page.Items[0].Topic);
        Assert.AreEqual("topic/4", page.Items[1].Topic);
    }

    [TestMethod]
    public async Task ClearItems_EmptiesCollectionAndResetsSelection()
    {
        var (page, _, _, _) = CreateSubject();
        Assert.IsFalse(page.HasItems);
        Assert.AreEqual(0, page.ItemCount);

        var msg = new MqttApplicationMessageBuilder().WithTopic("topic/a").Build();
        page.ImportMessages([new InflightPageImportedMessage(msg, DateTime.Now)]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);
        Assert.IsTrue(page.HasItems);
        Assert.AreEqual(1, page.ItemCount);
        page.SelectedItem = page.Items[0];

        page.ClearItems();

        Assert.IsEmpty(page.Items);
        Assert.IsFalse(page.HasItems);
        Assert.AreEqual(0, page.ItemCount);
        Assert.IsNull(page.SelectedItem);
    }

    [TestMethod]
    public void ClearFilter_ResetsFilterTextAndHasFilterText()
    {
        var (page, _, _, _) = CreateSubject();
        Assert.IsFalse(page.HasFilterText);

        page.FilterText = "sensors/";
        Assert.IsTrue(page.HasFilterText);

        page.ClearFilter();
        Assert.IsFalse(page.HasFilterText);
        Assert.AreEqual(string.Empty, page.FilterText);
    }

    [TestMethod]
    public async Task MultiCriteriaFiltering_FiltersByWildcardPayloadQosRetainAndUserProperty()
    {
        var (page, _, _, _) = CreateSubject();

        var match = new MqttApplicationMessageBuilder()
            .WithTopic("factory/line1/alarm")
            .WithPayload("CRITICAL: overheat")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(true)
            .WithUserProperty("severity", Encoding.UTF8.GetBytes("critical"))
            .Build();
        var other = new MqttApplicationMessageBuilder()
            .WithTopic("factory/line2/status")
            .WithPayload("ok")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtMostOnce)
            .WithRetainFlag(false)
            .WithUserProperty("severity", Encoding.UTF8.GetBytes("info"))
            .Build();

        page.ImportMessages([
            new InflightPageImportedMessage(match, DateTime.Now),
            new InflightPageImportedMessage(other, DateTime.Now)
        ]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);

        page.TopicMatchMode = InflightTopicMatchMode.MqttWildcard;
        page.FilterText = "factory/+/alarm";
        page.PayloadFilterText = "CRITICAL";
        page.PayloadCaseSensitive = true;
        page.IncludeQos0 = false;
        page.RetainFilterMode = InflightRetainFilterMode.RetainedOnly;
        page.UserPropertyKeyFilter = "severity";
        page.UserPropertyValueFilter = "crit";

        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);

        Assert.HasCount(1, page.Items);
        Assert.AreEqual("factory/line1/alarm", page.Items[0].Topic);
        Assert.IsTrue(page.HasActiveFilters);

        page.ClearFilter();
        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);
        Assert.IsFalse(page.HasActiveFilters);
    }

    [TestMethod]
    public async Task InvalidRegex_SetsValidationErrorWithoutThrowing()
    {
        var (page, _, _, _) = CreateSubject();
        page.TopicMatchMode = InflightTopicMatchMode.Regex;
        page.FilterText = "[broken-regex";

        await Eventually.WaitUntilAsync(() => page.HasFilterValidationError, timeoutMs: 2500);

        Assert.IsTrue(page.HasFilterValidationError);
        Assert.IsNotNull(page.FilterValidationError);

        page.FilterText = "^valid/.*";
        await Eventually.WaitUntilAsync(() => !page.HasFilterValidationError, timeoutMs: 2500);
        Assert.IsFalse(page.HasFilterValidationError);
    }

    [TestMethod]
    public async Task OneClickNoiseExclusion_ExcludesExactTopicAndPrefixAndRestores()
    {
        var (page, _, _, _) = CreateSubject();
        page.ImportMessages([
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("chatty/node1/hb").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("chatty/node1/metrics").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("important/alerts").Build(), DateTime.Now)
        ]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 3, timeoutMs: 2500);

        page.Items[0].ExcludeTopicPrefix();
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);

        Assert.AreEqual("important/alerts", page.Items[0].Topic);
        Assert.IsTrue(page.HasExcludedTopics);
        Assert.AreEqual("chatty/node1/#", page.ExcludedTopics[0]);

        page.RemoveExcludedTopic("chatty/node1/#");
        await Eventually.WaitUntilAsync(() => page.Items.Count == 3, timeoutMs: 2500);
        Assert.IsFalse(page.HasExcludedTopics);
    }

    [TestMethod]
    public async Task FilterPresets_SaveRecallDeleteAndPersistToState()
    {
        var (page, mqtt, subscriptions, state) = CreateSubject();
        page.TopicMatchMode = InflightTopicMatchMode.MqttWildcard;
        page.FilterText = "alerts/#";
        page.IncludeQos0 = false;
        page.RetainFilterMode = InflightRetainFilterMode.RetainedOnly;
        page.ExcludeTopic("alerts/debug/#");

        page.NewPresetName = "Critical Alerts";
        Assert.IsTrue(page.SaveFilterPreset());
        Assert.AreEqual(string.Empty, page.NewPresetName);
        Assert.HasCount(1, page.FilterPresets);

        page.ClearFilter();
        Assert.AreEqual(string.Empty, page.FilterText);
        Assert.IsTrue(page.IncludeQos0);

        page.ApplyFilterPreset(page.FilterPresets[0]);
        Assert.AreEqual(InflightTopicMatchMode.MqttWildcard, page.TopicMatchMode);
        Assert.AreEqual("alerts/#", page.FilterText);
        Assert.IsFalse(page.IncludeQos0);
        Assert.AreEqual(InflightRetainFilterMode.RetainedOnly, page.RetainFilterMode);
        Assert.HasCount(1, page.ExcludedTopics);

        // Persist and reload in a new ViewModel instance.
        await state.Write();
        var reloaded = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance,
            subscriptions,
            state);

        Assert.HasCount(1, reloaded.FilterPresets);
        Assert.AreEqual("Critical Alerts", reloaded.FilterPresets[0].Name);
        Assert.AreEqual("alerts/#", reloaded.FilterPresets[0].Criteria.TopicQuery);

        reloaded.DeleteFilterPreset(reloaded.FilterPresets[0]);
        Assert.IsEmpty(reloaded.FilterPresets);
    }

    [TestMethod]
    public async Task SubscriptionColorTags_ApplyToExistingAndIncomingMessages()
    {
        var (page, _, subscriptions, _) = CreateSubject();
        subscriptions.AddItem();
        var sub = subscriptions.Items.Collection[0];
        sub.Name = "Telemetry";
        sub.Topic = "telemetry/#";
        sub.SelectColorTag("#10B981");

        page.ImportMessages([
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("telemetry/cpu").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("other/topic").Build(), DateTime.Now)
        ]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);

        Assert.AreEqual("#10B981", page.Items[0].SubscriptionColorTag);
        Assert.IsTrue(page.Items[0].HasSubscriptionColorTag);
        Assert.IsNull(page.Items[1].SubscriptionColorTag);

        // Updating the subscription color updates already captured inflight items dynamically.
        sub.SelectColorTag("#F43F5E");
        Assert.AreEqual("#F43F5E", page.Items[0].SubscriptionColorTag);
    }

    [TestMethod]
    public async Task UnifiedTimeline_CapturesPublishedMessagesAndCorrelatesRequestResponse()
    {
        var (page, mqtt, _, _) = CreateSubject();
        var correlationBytes = Encoding.UTF8.GetBytes("corr-42");

        var requestMessage = new MqttApplicationMessageBuilder()
            .WithTopic("rpc/lights/set")
            .WithPayload("{\"on\":true}")
            .WithResponseTopic("rpc/lights/reply")
            .WithCorrelationData(correlationBytes)
            .Build();

        await mqtt.Publish(requestMessage, CancellationToken.None);

        var responseMessage = new MqttApplicationMessageBuilder()
            .WithTopic("rpc/lights/reply")
            .WithPayload("{\"ok\":true}")
            .WithCorrelationData(correlationBytes)
            .Build();
        page.ImportMessages([new InflightPageImportedMessage(responseMessage, DateTime.Now, InflightMessageDirection.Received)]);

        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);

        var reqItem = page.Items[0];
        var resItem = page.Items[1];
        Assert.AreEqual(InflightMessageDirection.Published, reqItem.Direction);
        Assert.IsTrue(reqItem.IsPublished);
        Assert.AreEqual(InflightMessageDirection.Received, resItem.Direction);

        InflightPageItemViewModel? scrolledTo = null;
        page.ScrollToItemRequested += item => scrolledTo = item;

        page.SelectedItem = reqItem;
        Assert.IsTrue(resItem.IsCorrelatedWithSelected);
        Assert.IsFalse(reqItem.IsCorrelatedWithSelected);
        Assert.AreEqual(1, reqItem.CorrelatedCount);
        Assert.AreEqual("Jump to Response", reqItem.JumpToCorrelatedLabel);

        Assert.IsTrue(page.JumpToCorrelated());
        Assert.AreSame(resItem, page.SelectedItem);
        Assert.AreSame(resItem, scrolledTo);
        Assert.IsTrue(reqItem.IsCorrelatedWithSelected);
        Assert.AreEqual("Jump to Request", resItem.JumpToCorrelatedLabel);

        // Disabling ShowPublishedMessages hides existing published messages immediately and stops capturing new ones.
        page.ShowPublishedMessages = false;
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);
        Assert.AreEqual(InflightMessageDirection.Received, page.Items[0].Direction);

        await mqtt.Publish(new MqttApplicationMessageBuilder().WithTopic("rpc/ignored").Build(), CancellationToken.None);
        Assert.HasCount(1, page.Items);

        // Selecting PublishedOnly direction automatically re-enables ShowPublishedMessages so published items are visible.
        page.DirectionFilterMode = InflightDirectionFilterMode.PublishedOnly;
        Assert.IsTrue(page.ShowPublishedMessages);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1 && page.Items[0].IsPublished, timeoutMs: 2500);
        Assert.AreEqual("rpc/lights/set", page.Items[0].Topic);
    }

    [TestMethod]
    public async Task SmartAutoScrollAndPinning_TrackUnseenMessagesAndFilterPinned()
    {
        var (page, _, _, _) = CreateSubject();
        InflightPageItemViewModel? lastScrolled = null;
        page.ScrollToItemRequested += item => lastScrolled = item;

        page.ImportMessages([
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("t/1").Build(), DateTime.Now)
        ]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);
        Assert.AreSame(page.Items[0], lastScrolled);

        // Pause auto-scroll (simulates user scrolling up).
        page.PauseAutoScroll();
        Assert.IsFalse(page.IsAutoScrollEnabled);
        Assert.IsTrue(page.ShowJumpToLatestButton);

        page.ImportMessages([
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("t/2").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("t/3").Build(), DateTime.Now)
        ]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 3, timeoutMs: 2500);

        Assert.AreEqual(2, page.UnseenNewItemsCount);
        StringAssert.Contains(page.JumpToLatestButtonText, "2 new");

        page.JumpToLatest();
        Assert.IsTrue(page.IsAutoScrollEnabled);
        Assert.AreEqual(0, page.UnseenNewItemsCount);
        Assert.IsFalse(page.ShowJumpToLatestButton);
        Assert.AreSame(page.Items[2], lastScrolled);

        // Pin item 2 and filter to PinnedOnly.
        page.TogglePin(page.Items[1]);
        Assert.IsTrue(page.Items[1].IsPinned);
        Assert.AreEqual(1, page.PinnedCount);

        page.ShowPinnedOnly = true;
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);
        Assert.AreEqual("t/2", page.Items[0].Topic);
    }

    [TestMethod]
    public async Task NavigateToTopic_FiltersImmediatelySelectsLatestMatchingItemAndActivatesPage()
    {
        var (page, _, _, _) = CreateSubject();
        var activated = 0;
        page.ActivationRequested += (_, _) => activated++;

        page.ImportMessages(
        [
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/temp").WithPayload("20").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/humidity").WithPayload("50").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/temp").WithPayload("21").Build(), DateTime.Now)
        ]);

        await Eventually.WaitUntilAsync(() => page.Items.Count == 3, timeoutMs: 2500);

        page.NavigateToTopic("sensors/temp");

        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 500);

        Assert.AreEqual(1, activated);
        Assert.AreEqual("sensors/temp", page.FilterText);
        Assert.HasCount(2, page.Items);
        Assert.IsNotNull(page.SelectedItem);
        Assert.AreEqual("sensors/temp", page.SelectedItem.Topic);
        Assert.AreEqual(3, page.SelectedItem.Number);
    }
}
