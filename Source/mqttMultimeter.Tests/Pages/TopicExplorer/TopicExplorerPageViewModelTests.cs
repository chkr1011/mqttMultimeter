using System;
using System.Buffers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.TopicExplorer;

[TestClass]
public sealed class TopicExplorerPageViewModelTests
{
    static (TopicExplorerPageViewModel Page, FakeMqttClientService Mqtt) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var page = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        return (page, mqtt);
    }

    [TestMethod]
    public async Task MessageStream_BuildsHierarchicalTopicTreeAndMetadataBadges()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/livingroom/temperature")
            .WithPayload(Encoding.UTF8.GetBytes("22.5"))
            .WithRetainFlag(true)
            .Build());

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/livingroom/humidity")
            .WithPayload(Encoding.UTF8.GetBytes("50"))
            .Build());

        await Eventually.WaitUntilAsync(() =>
            page.TrackedTopicCount == 2
            && page.TotalReceivedMessages == 2);

        Assert.HasCount(1, page.Nodes);
        var root = page.Nodes[0];
        Assert.AreEqual("home", root.Name);
        Assert.AreEqual("home", root.FullPath);
        Assert.AreEqual(2, root.DescendantTopicCount);
        Assert.AreEqual(2, root.SubtreeMessageCount);
        Assert.AreEqual(1, root.RetainedDescendantCount);

        var room = root.Nodes[0];
        Assert.AreEqual("livingroom", room.Name);
        Assert.AreEqual("home/livingroom", room.FullPath);
        Assert.AreEqual(2, room.DescendantTopicCount);
        Assert.AreEqual(1, room.RetainedDescendantCount);
        Assert.AreEqual(1, page.TotalRetainedTopics);
    }

    [TestMethod]
    public async Task TrackLatestMessageOnly_ReplacesPreviousMessageOnSameTopic()
    {
        var (page, mqtt) = CreateSubject();
        page.TrackLatestMessageOnly = true;
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("status/cpu").WithPayload("10").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("status/cpu").WithPayload("25").Build());

        await Eventually.WaitUntilAsync(() =>
            page.Nodes.Count == 1
            && page.Nodes[0].Nodes.Count == 1
            && page.Nodes[0].Nodes[0].Item.CurrentPayloadPreview == "25");

        var leaf = page.Nodes[0].Nodes[0];
        Assert.HasCount(1, leaf.Item.Messages);
        Assert.AreEqual("25", leaf.Item.CurrentPayloadPreview);
        Assert.AreEqual(2, leaf.Item.ReceivedMessageCount);

        page.Clear();
        Assert.IsFalse(page.HasNodes);
        Assert.IsNull(page.SelectedNode);
        Assert.AreEqual(0, page.TrackedTopicCount);
    }

    [TestMethod]
    public async Task SearchAndFilter_KeepsMatchingParentPathsVisible()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("home/livingroom/temperature").WithPayload("21").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("home/kitchen/light").WithPayload("on").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("office/desk/power").WithPayload("15W").Build());

        await Eventually.WaitUntilAsync(() => page.TrackedTopicCount == 3);

        // Substring filter
        page.SearchText = "temperature";
        page.ApplyFilterNow();

        Assert.HasCount(1, page.Nodes);
        Assert.AreEqual("home", page.Nodes[0].Name);
        Assert.HasCount(1, page.Nodes[0].Nodes);
        Assert.AreEqual("livingroom", page.Nodes[0].Nodes[0].Name);

        // Payload search toggle
        page.SearchText = "15W";
        page.SearchPayload = true;
        page.ApplyFilterNow();

        Assert.HasCount(1, page.Nodes);
        Assert.AreEqual("office", page.Nodes[0].Name);

        // Wildcard mode
        page.SearchPayload = false;
        page.FilterMode = TopicExplorerFilterMode.MqttWildcard;
        page.SearchText = "home/+/light";
        page.ApplyFilterNow();

        Assert.HasCount(1, page.Nodes);
        Assert.AreEqual("home", page.Nodes[0].Name);
        Assert.HasCount(1, page.Nodes[0].Nodes);
        Assert.AreEqual("kitchen", page.Nodes[0].Nodes[0].Name);

        // Clear search restores all
        page.ClearSearch();
        Assert.HasCount(2, page.Nodes);
    }

    [TestMethod]
    public async Task MuteSubtree_HidesExistingAndIgnoresIncomingUntilUnmuted()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("noisy/heartbeat/1").WithPayload("ping").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("app/status").WithPayload("ok").Build());

        await Eventually.WaitUntilAsync(() => page.TrackedTopicCount == 2);

        page.MuteSubtree("noisy");

        Assert.IsTrue(page.HasMutedSubtrees);
        Assert.HasCount(1, page.Nodes);
        Assert.AreEqual("app", page.Nodes[0].Name);

        // Incoming message under muted prefix is ignored locally
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("noisy/heartbeat/2").WithPayload("ping2").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("app/version").WithPayload("1.0").Build());

        await Eventually.WaitUntilAsync(() => page.TrackedTopicCount == 3);

        Assert.HasCount(1, page.Nodes);
        Assert.AreEqual("app", page.Nodes[0].Name);

        page.UnmuteAll();
        Assert.IsFalse(page.HasMutedSubtrees);
        Assert.HasCount(2, page.Nodes);
    }

    [TestMethod]
    public async Task BoundedMemory_EnforcesPerTopicHistoryAndTrackedTopicCap()
    {
        var (page, mqtt) = CreateSubject();
        page.MaxMessagesPerTopic = 3;
        page.MaxTrackedTopics = 2;
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        for (var i = 1; i <= 5; i++)
        {
            mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("sensor/a").WithPayload(i.ToString()).Build());
        }

        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("sensor/b").WithPayload("ok").Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder().WithTopic("sensor/c").WithPayload("overflow").Build());

        await Eventually.WaitUntilAsync(() => page.IsTopicLimitReached);

        Assert.AreEqual(2, page.TrackedTopicCount);
        Assert.IsTrue(page.IsTopicLimitReached);

        var sensorA = page.Nodes[0].Nodes[0];
        Assert.AreEqual("a", sensorA.Name);
        Assert.HasCount(3, sensorA.Item.Messages);
        Assert.AreEqual(5, sensorA.Item.ReceivedMessageCount);
        Assert.AreEqual("3", sensorA.Item.Messages[0].PayloadPreview);
        Assert.AreEqual("5", sensorA.Item.Messages[2].PayloadPreview);
    }

    [TestMethod]
    public async Task DeleteRetainedTopic_PublishesEmptyPayloadWithRetainTrueAndClearsIndicator()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("config/mode")
            .WithPayload("auto")
            .WithRetainFlag(true)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build());

        await Eventually.WaitUntilAsync(() => page.TotalRetainedTopics == 1);

        var leaf = page.Nodes[0].Nodes[0];
        Assert.IsTrue(leaf.Item.IsRetained);

        await page.DeleteRetainedTopicAsync("config/mode", MqttQualityOfServiceLevel.AtLeastOnce);

        Assert.HasCount(1, mqtt.PublishedMessages);
        Assert.IsFalse(leaf.Item.IsRetained);

        var published = mqtt.PublishedMessages[0];
        Assert.AreEqual("config/mode", published.Topic);
        Assert.IsTrue(published.Retain);
        Assert.AreEqual(0, published.Payload.Length);
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, published.QualityOfServiceLevel);
        Assert.AreEqual(0, page.TotalRetainedTopics);
    }

    [TestMethod]
    public void QuickPublish_RaisesEventWithTopicAndPayload()
    {
        var (page, _) = CreateSubject();
        string? receivedTopic = null;
        string? receivedPayload = null;

        page.QuickPublishRequested += (topic, payload) =>
        {
            receivedTopic = topic;
            receivedPayload = payload;
        };

        page.QuickPublish("devices/lamp/set", "{\"on\":true}");

        Assert.AreEqual("devices/lamp/set", receivedTopic);
        Assert.AreEqual("{\"on\":true}", receivedPayload);
    }

    [TestMethod]
    public async Task ToggleNodeExpanded_DoesNotThrowWhenTreeSourceNotInitialized()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/livingroom/temperature")
            .WithPayload("22")
            .Build());

        await Eventually.WaitUntilAsync(() => page.Nodes.Count == 1 && page.Nodes[0].Nodes.Count == 1);

        var root = page.Nodes[0];
        page.ToggleNodeExpanded(root);
        Assert.HasCount(1, page.Nodes);
    }

    [TestMethod]
    public async Task NavigateToTopic_SelectsExistingNodeClearsBlockingFiltersAndActivatesPage()
    {
        var (page, mqtt) = CreateSubject();
        var activated = 0;
        page.ActivationRequested += (_, _) => activated++;

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);
        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/livingroom/temperature")
            .WithPayload("22.5")
            .Build());
        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("office/desk/power")
            .WithPayload("15W")
            .Build());

        await Eventually.WaitUntilAsync(() => page.TrackedTopicCount == 2);

        // Apply a filter and mute that hide the target topic.
        page.SearchText = "office";
        page.ApplyFilterNow();
        page.MuteSubtree("home");

        page.NavigateToTopic("home/livingroom/temperature");

        Assert.AreEqual(1, activated);
        Assert.IsFalse(page.HasMutedSubtrees);
        Assert.AreEqual(string.Empty, page.SearchText);
        Assert.IsNotNull(page.SelectedNode);
        Assert.AreEqual("home/livingroom/temperature", page.SelectedNode.FullPath);
        Assert.IsTrue(page.Nodes[0].IsExpanded);
        Assert.IsTrue(page.Nodes[0].Nodes[0].IsExpanded);

        // Navigating to an unseen topic pre-fills the search filter and activates the page.
        page.NavigateToTopic("unseen/device/status");

        Assert.AreEqual(2, activated);
        Assert.AreEqual("unseen/device/status", page.SearchText);
        Assert.AreEqual(TopicExplorerFilterMode.Substring, page.FilterMode);
    }
}
