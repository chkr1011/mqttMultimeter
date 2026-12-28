using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Subscriptions;

[TestClass]
public sealed class SubscriptionsPageViewModelTests
{
    static (SubscriptionsPageViewModel Page, FakeMqttClientService Mqtt) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        return (new SubscriptionsPageViewModel(mqtt, state), mqtt);
    }

    [TestMethod]
    public async Task SubscribeAndUnsubscribe_DelegatesToMqttClientService()
    {
        var (page, mqtt) = CreateSubject();
        page.AddItem();
        var item = page.Items.Collection[0];
        item.Topic = "devices/#";

        await page.SubscribeItem(item);
        await page.UnsubscribeItem(item);

        Assert.HasCount(1, mqtt.SubscribedItems);
        Assert.AreSame(item, mqtt.SubscribedItems[0]);
        Assert.HasCount(1, mqtt.UnsubscribedItems);
        Assert.AreSame(item, mqtt.UnsubscribedItems[0]);
    }
}
