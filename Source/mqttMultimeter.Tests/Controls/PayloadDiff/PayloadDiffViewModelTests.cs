using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using mqttMultimeter.Controls.PayloadDiff;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Diff;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Controls.PayloadDiff;

[TestClass]
public sealed class PayloadDiffViewModelTests
{
    [TestCleanup]
    public void Cleanup()
    {
        PayloadDiffPreferences.ClearIgnoredFields();
    }

    [TestMethod]
    public async Task ViewModel_DefaultsToSideBySideAndNavigatesSemanticJsonChanges()
    {
        using var vm = new PayloadDiffViewModel();
        var left = new PayloadDiffInput("t", DateTime.UtcNow, Encoding.UTF8.GetBytes("""{"a":1,"b":2,"c":3}"""), "L");
        var right = new PayloadDiffInput("t", DateTime.UtcNow, Encoding.UTF8.GetBytes("""{"a":10,"b":2,"c":30}"""), "R");

        vm.SetInputs(left, right, isBaselinePinned: false);
        await vm.ComputeNowAsync();

        Assert.AreEqual(PayloadDiffViewMode.SideBySide, vm.ViewMode);
        Assert.IsTrue(vm.IsJsonAvailable);

        vm.SelectSemanticJsonMode();
        Assert.AreEqual(PayloadDiffViewMode.SemanticJson, vm.ViewMode);
        Assert.AreEqual(2, vm.JsonChanges.Count);
        Assert.AreEqual(2, vm.TotalChangeCount);
        Assert.AreEqual(0, vm.CurrentChangeIndex);
        Assert.IsTrue(vm.JsonChanges[0].IsActiveHunk);

        vm.NavigateNextChange();
        Assert.AreEqual(1, vm.CurrentChangeIndex);
        Assert.IsTrue(vm.JsonChanges[1].IsActiveHunk);

        vm.NavigateNextChange();
        Assert.AreEqual(0, vm.CurrentChangeIndex);

        vm.NavigatePreviousChange();
        Assert.AreEqual(1, vm.CurrentChangeIndex);
    }

    [TestMethod]
    public async Task ViewModel_IgnoredFieldsUpdateResults()
    {
        using var vm = new PayloadDiffViewModel();
        var left = new PayloadDiffInput("t", DateTime.UtcNow, Encoding.UTF8.GetBytes("""{"ts":1,"temp":21}"""), "L");
        var right = new PayloadDiffInput("t", DateTime.UtcNow, Encoding.UTF8.GetBytes("""{"ts":2,"temp":21}"""), "R");

        vm.SetInputs(left, right, isBaselinePinned: false);
        await vm.ComputeNowAsync();
        Assert.IsFalse(vm.IsIdentical);
        Assert.AreEqual(1, vm.JsonChanges.Count);

        vm.IgnoreField("ts");
        await vm.ComputeNowAsync();

        Assert.IsTrue(vm.IsIdentical);
        Assert.AreEqual(0, vm.JsonChanges.Count);
        Assert.IsTrue(vm.HasIgnoredMatches);
    }

    [TestMethod]
    public async Task TopicExplorerItem_ConsecutiveAndPinnedBaselineDiff()
    {
        var mqtt = new FakeMqttClientService();
        var page = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var item = new TopicExplorerItemViewModel(page, "devices/plc1/state");

        item.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("devices/plc1/state")
            .WithPayload(Encoding.UTF8.GetBytes("""{"mode":"init","count":1}"""))
            .Build());

        Assert.IsFalse(item.CanOpenDiff);

        item.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("devices/plc1/state")
            .WithPayload(Encoding.UTF8.GetBytes("""{"mode":"run","count":2}"""))
            .Build());

        item.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("devices/plc1/state")
            .WithPayload(Encoding.UTF8.GetBytes("""{"mode":"run","count":3}"""))
            .Build());

        Assert.IsTrue(item.CanOpenDiff);

        // Consecutive diff: select message #3 -> compares #2 (Left) vs #3 (Right).
        item.SelectedMessage = item.Messages[2];
        item.IsDiffModeActive = true;
        await item.PayloadDiff.ComputeNowAsync();

        Assert.AreEqual(1, item.PayloadDiff.JsonChanges.Count);
        Assert.AreEqual("count", item.PayloadDiff.JsonChanges[0].Path);

        // Pin message #1 as baseline -> compares #1 (Left) vs #3 (Right) showing cumulative drift (mode + count).
        item.TogglePinDiffBaseline(item.Messages[0]);
        await item.PayloadDiff.ComputeNowAsync();

        Assert.IsTrue(item.HasPinnedDiffBaseline);
        Assert.IsTrue(item.Messages[0].IsDiffBaseline);
        Assert.AreEqual(2, item.PayloadDiff.JsonChanges.Count);

        // Unpin baseline reverts to consecutive comparison.
        item.UnpinDiffBaseline();
        await item.PayloadDiff.ComputeNowAsync();

        Assert.IsFalse(item.HasPinnedDiffBaseline);
        Assert.IsFalse(item.Messages[0].IsDiffBaseline);
        Assert.AreEqual(1, item.PayloadDiff.JsonChanges.Count);
    }

    [TestMethod]
    public async Task InflightPage_CompareWithPreviousSameTopicAndPinnedBaseline()
    {
        var mqtt = new FakeMqttClientService { MaxUiItems = 100 };
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        var subscriptions = new SubscriptionsPageViewModel(mqtt, state);
        var page = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance,
            subscriptions,
            state);

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("sensors/a")
            .WithPayload(Encoding.UTF8.GetBytes("""{"v":1}"""))
            .Build());

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("sensors/b")
            .WithPayload(Encoding.UTF8.GetBytes("""{"other":99}"""))
            .Build());

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("sensors/a")
            .WithPayload(Encoding.UTF8.GetBytes("""{"v":2}"""))
            .Build());

        await Eventually.WaitUntilAsync(() => page.Items.Count == 3);

        var firstA = page.Items[0];
        var otherB = page.Items[1];
        var secondA = page.Items[2];

        // Compare secondA with previous on same topic -> ignores otherB and compares firstA vs secondA.
        page.CompareWithPreviousSameTopic(secondA);
        await page.PayloadDiff.ComputeNowAsync();

        Assert.IsTrue(page.IsDiffViewOpen);
        Assert.AreEqual(1, page.PayloadDiff.JsonChanges.Count);
        Assert.AreEqual("v", page.PayloadDiff.JsonChanges[0].Path);

        // Pin firstA as baseline, compare against arbitrary message otherB.
        page.ToggleDiffBaseline(firstA);
        page.CompareWithBaseline(otherB);
        await page.PayloadDiff.ComputeNowAsync();

        Assert.IsTrue(firstA.IsDiffBaseline);
        Assert.IsTrue(page.PayloadDiff.IsBaselinePinned);
        Assert.AreEqual(2, page.PayloadDiff.JsonChanges.Count);

        page.CloseDiffView();
        Assert.IsFalse(page.IsDiffViewOpen);
    }

    [TestMethod]
    public async Task TopicExplorerDiff_AutoSelectsLatestMessageWhenFirstMessageWasSelected()
    {
        var mqtt = new FakeMqttClientService();
        var explorer = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var topicItem = new TopicExplorerItemViewModel(explorer, "zigbee2mqtt/meter");

        topicItem.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("zigbee2mqtt/meter")
            .WithPayload(Encoding.UTF8.GetBytes("""{"power":10}"""))
            .Build());
        topicItem.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("zigbee2mqtt/meter")
            .WithPayload(Encoding.UTF8.GetBytes("""{"power":15}"""))
            .Build());
        topicItem.AddMessage(new MqttApplicationMessageBuilder()
            .WithTopic("zigbee2mqtt/meter")
            .WithPayload(Encoding.UTF8.GetBytes("""{"power":22}"""))
            .Build());

        // Initially message #0 (oldest) is selected.
        Assert.AreSame(topicItem.Messages[0], topicItem.SelectedMessage);

        // Enabling Diff jumps to the latest message so it immediately compares #2 vs #3 instead of showing empty state.
        topicItem.IsDiffModeActive = true;
        await topicItem.PayloadDiff.ComputeNowAsync();

        Assert.AreSame(topicItem.Messages[2], topicItem.SelectedMessage);
        Assert.IsTrue(topicItem.PayloadDiff.HasBothInputs);
        Assert.AreEqual(1, topicItem.PayloadDiff.JsonChanges.Count);
        Assert.AreEqual("15", topicItem.PayloadDiff.JsonChanges[0].LeftDisplay);
        Assert.AreEqual("22", topicItem.PayloadDiff.JsonChanges[0].RightDisplay);
    }

    [TestMethod]
    public async Task InflightDiffButton_OpensDiffAgainstPreviousOrPinnedBaseline()
    {
        var mqtt = new FakeMqttClientService();
        var page = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance);

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);
        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("sensors/a")
            .WithPayload(Encoding.UTF8.GetBytes("""{"v":1}"""))
            .Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("sensors/a")
            .WithPayload(Encoding.UTF8.GetBytes("""{"v":2}"""))
            .Build());

        await Eventually.WaitUntilAsync(() => page.Items.Count == 2);

        var second = page.Items[1];
        Assert.IsTrue(second.ShowDiffButton);

        second.DiffMessage();
        await page.PayloadDiff.ComputeNowAsync();

        Assert.IsTrue(page.IsDiffViewOpen);
        Assert.IsTrue(page.PayloadDiff.HasBothInputs);
        Assert.AreEqual("1", page.PayloadDiff.JsonChanges[0].LeftDisplay);
        Assert.AreEqual("2", page.PayloadDiff.JsonChanges[0].RightDisplay);
    }

    [TestMethod]
    public async Task PayloadDiffPreferences_PersistsIgnoredFieldsViaStateService()
    {
        var state = new InMemoryStateService();
        PayloadDiffPreferences.Initialize(state);

        CollectionAssert.Contains(PayloadDiffPreferences.CommonVolatileFields, "last_seen");
        PayloadDiffPreferences.AddIgnoredField("last_seen");
        PayloadDiffPreferences.AddIgnoredField("uptime");

        await state.Write();

        // Simulate clearing memory and re-initializing from persisted state.
        PayloadDiffPreferences.ClearIgnoredFields();
        Assert.AreEqual(0, PayloadDiffPreferences.GetIgnoredFields().Count);

        PayloadDiffPreferences.Initialize(state);
        var loaded = PayloadDiffPreferences.GetIgnoredFields();
        Assert.AreEqual(2, loaded.Count);
        Assert.AreEqual("last_seen", loaded[0]);
        Assert.AreEqual("uptime", loaded[1]);

        PayloadDiffPreferences.ClearIgnoredFields();
    }
}
