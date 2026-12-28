using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Subscriptions.State;

[TestClass]
public sealed class SubscriptionsPageStateFactoryTests
{
    [TestMethod]
    public void Create_MapsAllSubscriptionSettings()
    {
        var stateService = new InMemoryStateService();
        stateService.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        var page = new SubscriptionsPageViewModel(new FakeMqttClientService(), stateService);

        var item = new SubscriptionItemViewModel(page)
        {
            Name = "All Sensors",
            Topic = "sensors/#",
            NoLocal = true,
            RetainAsPublished = true
        };
        item.QualityOfServiceLevel.Value = MqttQualityOfServiceLevel.AtLeastOnce;
        item.RetainHandling.Value = MqttRetainHandling.DoNotSendOnSubscribe;
        page.Items.Collection.Add(item);

        var state = SubscriptionsPageStateFactory.Create(page);

        Assert.HasCount(1, state.Subscriptions);
        var saved = state.Subscriptions[0];
        Assert.AreEqual("All Sensors", saved.Name);
        Assert.AreEqual("sensors/#", saved.Topic);
        Assert.IsTrue(saved.NoLocal);
        Assert.IsTrue(saved.RetainAsPublished);
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, saved.QualityOfServiceLevel);
        Assert.AreEqual(MqttRetainHandling.DoNotSendOnSubscribe, saved.RetainHandling);
    }
}
