using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Pages.Publish;

[TestClass]
public sealed class PublishPageViewModelTests
{
    static (PublishPageViewModel Page, FakeMqttClientService Mqtt) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(PublishPageState.Key, new PublishPageState());
        return (new PublishPageViewModel(mqtt, state), mqtt);
    }

    [TestMethod]
    public async Task PublishItem_CallsMqttClientServiceAndAppliesResponse()
    {
        var (page, mqtt) = CreateSubject();
        page.AddItem();
        var item = page.Items.SelectedItem!;
        item.Topic = "test/topic";

        await page.PublishItem(item);

        Assert.HasCount(1, mqtt.PublishedItems);
        Assert.AreSame(item, mqtt.PublishedItems[0]);
        Assert.AreEqual(MqttClientPublishReasonCode.Success.ToString(), item.Response.ReasonCodeText);
    }

    [TestMethod]
    public void RepeatMessage_CreatesPublishItemAndRequestsPageActivation()
    {
        var (page, _) = CreateSubject();
        var activationRequested = false;
        page.ActivationRequested += (_, _) => activationRequested = true;

        var message = new MqttApplicationMessageBuilder()
            .WithTopic("factory/line1/status")
            .WithContentType("text/plain")
            .WithPayload(Encoding.UTF8.GetBytes("running"))
            .Build();
        var inflightItem = InflightPageItemViewModelFactory.Create(message, 1, DateTime.UtcNow);

        page.RepeatMessage(inflightItem);

        Assert.IsTrue(activationRequested);
        Assert.HasCount(1, page.Items.Collection);
        var repeated = page.Items.Collection[0];
        Assert.AreSame(repeated, page.Items.SelectedItem);
        Assert.AreEqual("Repeat 'factory/line1/status'", repeated.Name);
        Assert.AreEqual("factory/line1/status", repeated.Topic);
        Assert.AreEqual("text/plain", repeated.ContentType);
        Assert.AreEqual("running", repeated.Payload);
    }
}
