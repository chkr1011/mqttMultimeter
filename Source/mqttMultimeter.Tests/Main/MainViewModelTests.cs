using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;
using mqttMultimeter.Main;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Scripts.State;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Pages.TrafficProfiler;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Sidebar;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Main;

[TestClass]
public sealed class MainViewModelTests
{
    static (MainViewModel Main, FakeMqttClientService Mqtt, AppUpdateService UpdateService, InMemoryStateService State) CreateSubject(
        AppUpdateService? updateService = null,
        InMemoryStateService? state = null)
    {
        var mqtt = new FakeMqttClientService();
        state ??= new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        state.Set(ScriptsPageState.Key, new ScriptsPageState());

        var serializer = new JsonSerializerService();
        updateService ??= new AppUpdateService(serializer, state);
        var sidebarService = new SidebarService(state);
        var themeService = new ThemeService(state);
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);
        var scriptSessionStore = new ScriptSessionStore();
        var scriptEngine = new JavaScriptEngineService(scriptSessionStore, NullLogger<JavaScriptEngineService>.Instance);
        var scriptHooks = new ScriptHookService(scriptEngine, NullLogger<ScriptHookService>.Instance);
        var scriptAdapter = new ScriptClientAdapter(mqtt, connectionPage, publishPage, subscriptionsPage);
        var scriptsPage = new ScriptsPageViewModel(scriptEngine, scriptHooks, scriptSessionStore, scriptAdapter, state);
        var inflightPage = new InflightPageViewModel(mqtt, new InflightPageItemExportService(), NullLogger<InflightPageViewModel>.Instance);
        var topicExplorerPage = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var payloadChartsPage = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance, state);
        var brokerDashboardPage = new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance);
        var trafficProfilerPage = new TrafficProfilerPageViewModel(mqtt, NullLogger<TrafficProfilerPageViewModel>.Instance);
        var packetInspectorPage = new PacketInspectorPageViewModel(mqtt);
        var infoPage = new InfoPageViewModel(updateService);
        var logPage = new LogPageViewModel(mqtt);
        var settingsPage = new SettingsPageViewModel(themeService, sidebarService, updateService);

        var main = new MainViewModel(
            connectionPage,
            publishPage,
            subscriptionsPage,
            scriptsPage,
            inflightPage,
            topicExplorerPage,
            payloadChartsPage,
            brokerDashboardPage,
            trafficProfilerPage,
            packetInspectorPage,
            infoPage,
            logPage,
            settingsPage,
            mqtt,
            sidebarService,
            themeService,
            updateService);

        return (main, mqtt, updateService, state);
    }

    [TestMethod]
    public async Task ToggleConnectionAsync_ConnectsAndDisconnectsSelectedItem()
    {
        var (main, mqtt, _, _) = CreateSubject();
        main.ConnectionPage.AddItem();
        main.ConnectionPage.Items.SelectedItem!.Name = "Home Assistant";

        Assert.AreEqual("mqttMultimeter", main.WindowTitle);

        await main.ToggleConnectionAsync();
        Assert.IsTrue(main.ConnectionPage.IsConnected);
        Assert.HasCount(1, mqtt.ConnectCalls);
        Assert.AreEqual("Home Assistant - mqttMultimeter", main.WindowTitle);

        main.ConnectionPage.Items.SelectedItem.Name = "Smart Home";
        Assert.AreEqual("Smart Home - mqttMultimeter", main.WindowTitle);

        await main.ToggleConnectionAsync();
        Assert.AreEqual("mqttMultimeter", main.WindowTitle);
        Assert.IsFalse(main.ConnectionPage.IsConnected);
        Assert.AreEqual(1, mqtt.DisconnectCalls);
    }

    [TestMethod]
    public void ThemeProperties_UpdateWhenThemeServiceToggles()
    {
        var (main, _, _, _) = CreateSubject();

        Assert.IsTrue(main.IsDarkTheme);
        Assert.AreEqual("Switch to Light theme", main.ThemeToggleTooltip);

        main.ToggleThemeCommand.Execute().Subscribe();

        Assert.IsFalse(main.IsDarkTheme);
        Assert.AreEqual("Switch to Dark theme", main.ThemeToggleTooltip);
    }

    [TestMethod]
    public async Task UpdateCheckCompleted_ShowsUpdateDialogOnceAndCanBeReopenedManually()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "body": "* New release",
                                "html_url": "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0",
                                "draft": false,
                                "prerelease": false
                              },
                              {
                                "tag_name": "v2026.11.0",
                                "body": "* Previous release",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        string? openedUrl = null;
        var updateService = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json),
            url => openedUrl = url);

        var (main, _, _, _) = CreateSubject(updateService);

        await updateService.CheckForUpdatesAsync();

        var dialog = main.OverlayContent as UpdateAvailableViewModel;
        Assert.IsNotNull(dialog);
        Assert.AreEqual("v1.10.0.318", dialog.CurrentVersion);
        Assert.AreEqual("v2026.12.0", dialog.LatestVersion);
        Assert.HasCount(2, dialog.Releases);

        dialog.CancelCommand.Execute().Subscribe();
        Assert.IsNull(main.OverlayContent);

        // Subsequent check completions must not automatically re-open the startup prompt.
        await updateService.CheckForUpdatesAsync();
        Assert.IsNull(main.OverlayContent);

        // Manual reopen (e.g. clicking the status bar badge) opens it again.
        main.ShowUpdateAvailableDialog();
        var reopened = main.OverlayContent as UpdateAvailableViewModel;
        Assert.IsNotNull(reopened);

        reopened.DownloadCommand.Execute().Subscribe();
        Assert.IsNull(main.OverlayContent);
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0", openedUrl);
    }

    [TestMethod]
    public async Task UpdateCheckCompleted_QueuesBehindExistingOverlay()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "body": "* New release",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        var updateService = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json));

        var (main, _, _, _) = CreateSubject(updateService);

        var firstOverlay = new object();
        main.ShowOverlay(firstOverlay);

        await updateService.CheckForUpdatesAsync();

        Assert.AreSame(firstOverlay, main.OverlayContent);

        main.CloseOverlay(firstOverlay);
        Assert.IsInstanceOfType<UpdateAvailableViewModel>(main.OverlayContent);
    }

    [TestMethod]
    public async Task TrafficProfilerNavigation_ActivatesTopicExplorerAndInflight()
    {
        var (main, mqtt, _, _) = CreateSubject();
        object? lastActivatedPage = null;
        main.ActivatePageRequested += (sender, _) => lastActivatedPage = sender;

        mqtt.ConnectMessageStream(bufferMs: 10);
        mqtt.EmitMessage(new MQTTnet.MqttApplicationMessageBuilder()
            .WithTopic("plant/boiler/temp")
            .WithPayload("82.4")
            .Build());

        await Eventually.WaitUntilAsync(() =>
            main.TopicExplorerPage.TrackedTopicCount == 1
            && main.InflightPage.Items.Count == 1,
            timeoutMs: 2500);

        main.TrafficProfilerPage.FlushTick(DateTimeOffset.UtcNow, elapsedSecondsOverride: 1.0);
        var topTopic = main.TrafficProfilerPage.TopTopics[0];

        main.TrafficProfilerPage.InspectTopicInExplorer(topTopic);
        Assert.AreSame(main.TopicExplorerPage, lastActivatedPage);
        Assert.AreSame(main.TopicExplorerPage, main.SelectedPage);
        Assert.IsTrue(main.IsTopicExplorerPageSelected);
        Assert.IsNotNull(main.TopicExplorerPage.SelectedNode);
        Assert.AreEqual("plant/boiler/temp", main.TopicExplorerPage.SelectedNode.FullPath);

        main.TrafficProfilerPage.InspectTopicInInflight(topTopic);
        Assert.AreSame(main.InflightPage, lastActivatedPage);
        Assert.AreSame(main.InflightPage, main.SelectedPage);
        Assert.IsTrue(main.IsInflightPageSelected);
        Assert.AreEqual("plant/boiler/temp", main.InflightPage.FilterText);
        Assert.IsNotNull(main.InflightPage.SelectedItem);
        Assert.AreEqual("plant/boiler/temp", main.InflightPage.SelectedItem.Topic);
    }

    [TestMethod]
    public void SelectPage_UpdatesSelectedPageAndActiveFlags()
    {
        var (main, _, _, _) = CreateSubject();

        Assert.AreSame(main.ConnectionPage, main.SelectedPage);
        Assert.IsTrue(main.IsConnectionPageSelected);
        Assert.IsFalse(main.IsTrafficProfilerPageSelected);

        main.SelectPageCommand.Execute(main.TrafficProfilerPage).Subscribe();

        Assert.AreSame(main.TrafficProfilerPage, main.SelectedPage);
        Assert.IsFalse(main.IsConnectionPageSelected);
        Assert.IsTrue(main.IsTrafficProfilerPageSelected);

        main.SelectPageCommand.Execute(main.SettingsPage).Subscribe();

        Assert.AreSame(main.SettingsPage, main.SelectedPage);
        Assert.IsFalse(main.IsTrafficProfilerPageSelected);
        Assert.IsTrue(main.IsSettingsPageSelected);
    }

    [TestMethod]
    public async Task SidebarExpandedState_TogglesAndPersistsAcrossSessions()
    {
        var (main, _, _, state) = CreateSubject();

        Assert.IsFalse(main.IsSidebarExpanded);
        Assert.IsTrue(main.SettingsPage.IsSidebarCompact);

        main.ToggleSidebarCommand.Execute().Subscribe();

        Assert.IsTrue(main.IsSidebarExpanded);
        Assert.IsTrue(main.SettingsPage.IsSidebarExpanded);

        await state.Write();

        var (reloaded, _, _, _) = CreateSubject(state: state);
        Assert.IsTrue(reloaded.IsSidebarExpanded);
        Assert.IsTrue(reloaded.SettingsPage.IsSidebarExpanded);
    }
}
