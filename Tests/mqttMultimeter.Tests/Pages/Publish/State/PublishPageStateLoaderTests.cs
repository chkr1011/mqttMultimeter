using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Services.State.Model;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Publish.State;

[TestClass]
public sealed class PublishPageStateLoaderTests
{
    static PublishPageViewModel CreateEmptyPage()
    {
        var state = new InMemoryStateService();
        state.Set(PublishPageState.Key, new PublishPageState());
        return new PublishPageViewModel(new FakeMqttClientService(), state);
    }

    [TestMethod]
    public void Apply_AddsDefaultDemoItem_WhenStateIsNull()
    {
        var page = CreateEmptyPage();

        PublishPageStateLoader.Apply(page, null);

        Assert.HasCount(1, page.Items.Collection);
        Assert.AreEqual("Untitled", page.Items.Collection[0].Name);
    }

    [TestMethod]
    public void Apply_RestoresPublishPropertiesAndUserProperties()
    {
        var page = CreateEmptyPage();
        var state = new PublishPageState
        {
            Publishes =
            [
                new PublishState
                {
                    Name = "Command",
                    Topic = "devices/1/cmd",
                    Retain = true,
                    QualityOfServiceLevel = MqttQualityOfServiceLevel.ExactlyOnce,
                    Payload = "reboot",
                    UserProperties = [new UserProperty { Name = "source", Value = "admin" }]
                }
            ]
        };

        PublishPageStateLoader.Apply(page, state);

        Assert.HasCount(1, page.Items.Collection);
        var item = page.Items.Collection[0];
        Assert.AreEqual("Command", item.Name);
        Assert.AreEqual("devices/1/cmd", item.Topic);
        Assert.IsTrue(item.Retain);
        Assert.AreEqual(MqttQualityOfServiceLevel.ExactlyOnce, item.QualityOfServiceLevel.Value);
        Assert.AreEqual("reboot", item.Payload);
        Assert.HasCount(1, item.UserProperties.Items);
        Assert.AreEqual("source", item.UserProperties.Items[0].Name);
        Assert.AreEqual("admin", item.UserProperties.Items[0].Value);
    }
}
