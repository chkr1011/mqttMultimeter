using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Publish.State;

[TestClass]
public sealed class PublishPageStateFactoryTests
{
    [TestMethod]
    public void Create_MapsPublishItemsAndUserProperties()
    {
        var stateService = new InMemoryStateService();
        stateService.Set(PublishPageState.Key, new PublishPageState());
        var page = new PublishPageViewModel(new FakeMqttClientService(), stateService);

        var item = new PublishItemViewModel(page)
        {
            Name = "Telemetry",
            Topic = "sensors/temp",
            Retain = true,
            ContentType = "application/json",
            ResponseTopic = "sensors/reply",
            SubscriptionIdentifier = 7,
            TopicAlias = 2,
            MessageExpiryInterval = 60,
            Payload = "{\"temp\":21.5}"
        };
        item.QualityOfServiceLevel.Value = MqttQualityOfServiceLevel.AtLeastOnce;
        item.PayloadFormatIndicator.Value = MqttPayloadFormatIndicator.CharacterData;
        item.UserProperties.AddItem("unit", "celsius");
        page.Items.Collection.Add(item);

        var state = PublishPageStateFactory.Create(page);

        Assert.HasCount(1, state.Publishes);
        var saved = state.Publishes[0];
        Assert.AreEqual("Telemetry", saved.Name);
        Assert.AreEqual("sensors/temp", saved.Topic);
        Assert.IsTrue(saved.Retain);
        Assert.AreEqual("application/json", saved.ContentType);
        Assert.AreEqual("sensors/reply", saved.ResponseTopic);
        Assert.AreEqual(7u, saved.SubscriptionIdentifier);
        Assert.AreEqual(2, saved.TopicAlias);
        Assert.AreEqual(60u, saved.MessageExpiryInterval);
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, saved.QualityOfServiceLevel);
        Assert.AreEqual(MqttPayloadFormatIndicator.CharacterData, saved.PayloadFormatIndicator);
        Assert.AreEqual("{\"temp\":21.5}", saved.Payload);
        Assert.HasCount(1, saved.UserProperties);
        Assert.AreEqual("unit", saved.UserProperties[0].Name);
        Assert.AreEqual("celsius", saved.UserProperties[0].Value);
    }
}
