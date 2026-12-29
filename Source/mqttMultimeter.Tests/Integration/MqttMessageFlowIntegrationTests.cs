using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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
using MQTTnet;

namespace mqttMultimeter.Tests.Integration;

[TestClass]
public sealed class MqttMessageFlowIntegrationTests
{
    [TestMethod]
    public async Task IncomingMessage_FlowsToInflightAndTopicExplorer_AndRepeatActivatesPublishPage()
    {
        var mqtt = new FakeMqttClientService
        {
            ReceivedMessagesCount = 42,
            NotifiedMessagesCount = 40,
            BufferedMessagesCount = 1,
            DroppedMessagesCount = 1,
            IsDroppingMessagesOnOverload = true
        };
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        state.Set(ScriptsPageState.Key, new ScriptsPageState());

        var serializer = new JsonSerializerService();
        var sidebarService = new SidebarService(state);
        var themeService = new ThemeService(state);
        var updateService = new AppUpdateService(serializer, state);
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);
        var scriptStore = new ScriptSessionStore();
        var scriptEngine = new JavaScriptEngineService(scriptStore, NullLogger<JavaScriptEngineService>.Instance);
        var scriptHooks = new ScriptHookService(scriptEngine, NullLogger<ScriptHookService>.Instance);
        var scriptAdapter = new ScriptClientAdapter(mqtt, connectionPage, publishPage, subscriptionsPage);
        var scriptsPage = new ScriptsPageViewModel(scriptEngine, scriptHooks, scriptStore, scriptAdapter, state);

        var main = new MainViewModel(
            connectionPage,
            publishPage,
            subscriptionsPage,
            scriptsPage,
            new InflightPageViewModel(mqtt, new InflightPageItemExportService(), NullLogger<InflightPageViewModel>.Instance),
            new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance),
            new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance, state),
            new BrokerDashboardPageViewModel(mqtt, NullLogger<BrokerDashboardPageViewModel>.Instance),
            new TrafficProfilerPageViewModel(mqtt, NullLogger<TrafficProfilerPageViewModel>.Instance),
            new PacketInspectorPageViewModel(mqtt),
            new InfoPageViewModel(updateService),
            new LogPageViewModel(mqtt),
            new SettingsPageViewModel(themeService, sidebarService, updateService),
            mqtt,
            sidebarService,
            themeService,
            updateService);

        object? activatedPage = null;
        main.ActivatePageRequested += (sender, _) => activatedPage = sender;

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100, counterUpdateMs: 10);
        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("factory/zone1/alarm")
            .WithPayload(Encoding.UTF8.GetBytes("overheat"))
            .Build());

        await Eventually.WaitUntilAsync(() => main.InflightPage.Items.Count == 1 && main.TopicExplorerPage.HasNodes, timeoutMs: 2500);

        Assert.HasCount(1, main.InflightPage.Items);
        var inflightItem = main.InflightPage.Items[0];
        Assert.AreEqual("factory/zone1/alarm", inflightItem.Topic);

        // Repeat from TopicExplorer forwards to PublishPage and requests activation.
        main.TopicExplorerPage.RepeatMessage(inflightItem);

        Assert.AreSame(main.PublishPage, activatedPage);
        Assert.AreSame(main.PublishPage, main.SelectedPage);
        Assert.HasCount(1, main.PublishPage.Items.Collection);
        var repeated = main.PublishPage.Items.Collection[0];
        Assert.AreEqual("factory/zone1/alarm", repeated.Topic);
        Assert.AreEqual("overheat", repeated.Payload);

        // Disconnecting flushes final counters into MainViewModel.
        mqtt.DisconnectMessageStream();

        Assert.AreEqual(42, main.ReceivedCounter);
        Assert.AreEqual(40, main.NotifiedCounter);
        Assert.AreEqual(1, main.BufferedCounter);
        Assert.AreEqual(1, main.DroppedCounter);
        Assert.IsTrue(main.HasDroppedMessages);
        Assert.IsTrue(main.ShowDroppedCounter);
    }
}
