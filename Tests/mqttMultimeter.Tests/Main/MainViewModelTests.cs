using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Main;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Main;

[TestClass]
public sealed class MainViewModelTests
{
    static (MainViewModel Main, FakeMqttClientService Mqtt) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());

        var serializer = new JsonSerializerService();
        var themeService = new ThemeService(state);
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);
        var inflightPage = new InflightPageViewModel(mqtt, new InflightPageItemExportService(), NullLogger<InflightPageViewModel>.Instance);
        var topicExplorerPage = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var packetInspectorPage = new PacketInspectorPageViewModel(mqtt);
        var infoPage = new InfoPageViewModel(new AppUpdateService(serializer));
        var logPage = new LogPageViewModel(mqtt);

        var main = new MainViewModel(
            connectionPage,
            publishPage,
            subscriptionsPage,
            inflightPage,
            topicExplorerPage,
            packetInspectorPage,
            infoPage,
            logPage,
            mqtt,
            themeService);

        return (main, mqtt);
    }

    [TestMethod]
    public async Task ToggleConnectionAsync_ConnectsAndDisconnectsSelectedItem()
    {
        var (main, mqtt) = CreateSubject();
        main.ConnectionPage.AddItem();

        await main.ToggleConnectionAsync();
        Assert.IsTrue(main.ConnectionPage.IsConnected);
        Assert.HasCount(1, mqtt.ConnectCalls);

        await main.ToggleConnectionAsync();
        Assert.IsFalse(main.ConnectionPage.IsConnected);
        Assert.AreEqual(1, mqtt.DisconnectCalls);
    }

    [TestMethod]
    public void ThemeProperties_UpdateWhenThemeServiceToggles()
    {
        var (main, _) = CreateSubject();

        Assert.IsTrue(main.IsDarkTheme);
        Assert.AreEqual("Switch to Light theme", main.ThemeToggleTooltip);

        main.ToggleThemeCommand.Execute().Subscribe();

        Assert.IsFalse(main.IsDarkTheme);
        Assert.AreEqual("Switch to Dark theme", main.ThemeToggleTooltip);
    }
}
