using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Subscriptions.State;

[TestClass]
public sealed class SubscriptionsPageStateLoaderTests
{
    static SubscriptionsPageViewModel CreateEmptyPage()
    {
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        return new SubscriptionsPageViewModel(new FakeMqttClientService(), state);
    }

    [TestMethod]
    public void Apply_AddsDefaultItem_WhenStateIsNull()
    {
        var page = CreateEmptyPage();

        SubscriptionsPageStateLoader.Apply(page, null);

        Assert.HasCount(1, page.Items.Collection);
        Assert.AreEqual("Untitled", page.Items.Collection[0].Name);
    }

    [TestMethod]
    public void Apply_RestoresSubscriptionOptions()
    {
        var page = CreateEmptyPage();
        var state = new SubscriptionsPageState
        {
            Subscriptions =
            [
                new SubscriptionState
                {
                    Name = "Alerts",
                    Topic = "alerts/+",
                    NoLocal = true,
                    RetainAsPublished = true,
                    QualityOfServiceLevel = MqttQualityOfServiceLevel.ExactlyOnce,
                    RetainHandling = MqttRetainHandling.SendAtSubscribeIfNewSubscriptionOnly
                }
            ]
        };

        SubscriptionsPageStateLoader.Apply(page, state);

        Assert.HasCount(1, page.Items.Collection);
        var item = page.Items.Collection[0];
        Assert.AreEqual("Alerts", item.Name);
        Assert.AreEqual("alerts/+", item.Topic);
        Assert.IsTrue(item.NoLocal);
        Assert.IsTrue(item.RetainAsPublished);
        Assert.AreEqual(MqttQualityOfServiceLevel.ExactlyOnce, item.QualityOfServiceLevel.Value);
        Assert.AreEqual(MqttRetainHandling.SendAtSubscribeIfNewSubscriptionOnly, item.RetainHandling.Value);
    }
}
