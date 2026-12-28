using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Services.Scripting;

[TestClass]
public sealed class ScriptClientAdapterTests
{
    static (
        ScriptClientAdapter Adapter,
        FakeMqttClientService Mqtt,
        ConnectionPageViewModel ConnectionPage,
        PublishPageViewModel PublishPage,
        SubscriptionsPageViewModel SubscriptionsPage) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());

        var serializer = new JsonSerializerService();
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);

        var adapter = new ScriptClientAdapter(mqtt, connectionPage, publishPage, subscriptionsPage);
        return (adapter, mqtt, connectionPage, publishPage, subscriptionsPage);
    }

    [TestMethod]
    public async Task ConnectAndDisconnect_SelectsNamedConnectionProfileAndUpdatesUiState()
    {
        var (adapter, mqtt, connectionPage, _, _) = CreateSubject();

        connectionPage.AddItem();
        connectionPage.Items.Collection[0].Name = "Local Dev";
        connectionPage.AddItem();
        connectionPage.Items.Collection[1].Name = "Home Assistant";

        var result = await adapter.ConnectAsync("Home Assistant");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("Home Assistant", result.ConnectionName);
        Assert.IsTrue(adapter.IsConnected);
        Assert.AreEqual("Home Assistant", adapter.ActiveConnectionName);
        Assert.AreSame(connectionPage.Items.Collection[1], connectionPage.Items.SelectedItem);
        Assert.IsTrue(connectionPage.IsConnected);
        Assert.HasCount(1, mqtt.ConnectCalls);

        await adapter.DisconnectAsync();

        Assert.IsFalse(adapter.IsConnected);
        Assert.IsNull(adapter.ActiveConnectionName);
        Assert.IsFalse(connectionPage.IsConnected);
        Assert.AreEqual(1, mqtt.DisconnectCalls);
    }

    [TestMethod]
    public async Task ConnectAsync_UnknownProfileThrowsHelpfulErrorWithAvailableProfiles()
    {
        var (adapter, _, connectionPage, _, _) = CreateSubject();
        connectionPage.AddItem();
        connectionPage.Items.Collection[0].Name = "Home Assistant";

        var ex = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => adapter.ConnectAsync("Missing Broker"));
        StringAssert.Contains(ex.Message, "Home Assistant");
    }

    [TestMethod]
    public async Task PublishItemAndSubscribeItem_InvokeSavedTemplatesAndSupportOverrides()
    {
        var (adapter, mqtt, _, publishPage, subscriptionsPage) = CreateSubject();

        publishPage.AddItem();
        var pubItem = publishPage.Items.Collection[0];
        pubItem.Name = "Restart Bridge";
        pubItem.Topic = "zigbee2mqtt/bridge/request/restart";
        pubItem.Payload = "{}";

        subscriptionsPage.AddItem();
        var subItem = subscriptionsPage.Items.Collection[0];
        subItem.Name = "Bridge State";
        subItem.Topic = "zigbee2mqtt/bridge/state";

        var subResult = await adapter.SubscribeItemAsync("Bridge State");
        Assert.IsTrue(subResult.IsSuccess);
        Assert.HasCount(1, mqtt.SubscribedItems);

        var pubResult = await adapter.PublishItemAsync("Restart Bridge");
        Assert.IsTrue(pubResult.IsSuccess);
        Assert.HasCount(1, mqtt.PublishedItems);

        var overrideResult = await adapter.PublishItemAsync(
            "Restart Bridge",
            new ScriptPublishOverrides
            {
                PayloadBytes = Encoding.UTF8.GetBytes("""{"force":true}"""),
                Retain = true
            });

        Assert.IsTrue(overrideResult.IsSuccess);
        Assert.HasCount(1, mqtt.PublishedMessages);
        Assert.IsTrue(mqtt.PublishedMessages[0].Retain);
        Assert.AreEqual("""{"force":true}""", Encoding.UTF8.GetString(mqtt.PublishedMessages[0].Payload));
    }

    [TestMethod]
    public async Task WaitForMessageAsync_ResolvesMatchingMessageAndTimesOutWhenNoneArrives()
    {
        var (adapter, mqtt, _, _, _) = CreateSubject();
        mqtt.ConnectMessageStream();

        var waitTask = adapter.WaitForMessageAsync("home/+/temperature", timeoutMs: 2000);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/kitchen/humidity")
            .WithPayload("55"u8.ToArray())
            .Build());

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("home/kitchen/temperature")
            .WithPayload("21.8"u8.ToArray())
            .Build());

        var matched = await waitTask;
        Assert.AreEqual("home/kitchen/temperature", matched.Topic);
        Assert.AreEqual("21.8", matched.Payload);

        await Assert.ThrowsExactlyAsync<TimeoutException>(
            () => adapter.WaitForMessageAsync("home/never/arrives", timeoutMs: 60));
    }
}
