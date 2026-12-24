using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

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
    public async Task MessageStream_BuildsHierarchicalTopicTree()
    {
        var (page, mqtt) = CreateSubject();
        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/livingroom/temperature")
            .WithPayload(Encoding.UTF8.GetBytes("22.5"))
            .Build());

        await Eventually.WaitUntilAsync(() =>
            page.Nodes.Count == 1
            && page.Nodes[0].Nodes.Count == 1
            && page.Nodes[0].Nodes[0].Nodes.Count == 1
            && page.Nodes[0].Nodes[0].Nodes[0].Item.Messages.Count == 1);

        Assert.HasCount(1, page.Nodes);
        var root = page.Nodes[0];
        Assert.AreEqual("home", root.Name);

        Assert.HasCount(1, root.Nodes);
        var room = root.Nodes[0];
        Assert.AreEqual("livingroom", room.Name);

        Assert.HasCount(1, room.Nodes);
        var sensor = room.Nodes[0];
        Assert.AreEqual("temperature", sensor.Name);
        Assert.HasCount(1, sensor.Item.Messages);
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

        page.Clear();
        Assert.IsFalse(page.HasNodes);
        Assert.IsNull(page.SelectedNode);
    }
}
