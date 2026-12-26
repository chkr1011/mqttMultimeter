using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Publish.State;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Scripts.State;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Pages.Scripts;

[TestClass]
public sealed class ScriptsPageViewModelTests
{
    static (
        ScriptsPageViewModel Page,
        ScriptHookService Hooks,
        ScriptSessionStore Store,
        FakeMqttClientService Mqtt,
        ConnectionPageViewModel ConnectionPage,
        InMemoryStateService State) CreateSubject(ScriptsPageState? initialState = null)
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        state.Set(PublishPageState.Key, new PublishPageState());
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        if (initialState is not null)
        {
            state.Set(ScriptsPageState.Key, initialState);
        }

        var serializer = new JsonSerializerService();
        var connectionPage = new ConnectionPageViewModel(mqtt, state, new ConnectionExportService(serializer));
        var publishPage = new PublishPageViewModel(mqtt, state);
        var subscriptionsPage = new SubscriptionsPageViewModel(mqtt, state);
        var adapter = new ScriptClientAdapter(mqtt, connectionPage, publishPage, subscriptionsPage);

        var store = new ScriptSessionStore();
        var engine = new JavaScriptEngineService(store, NullLogger<JavaScriptEngineService>.Instance);
        var hooks = new ScriptHookService(engine, NullLogger<ScriptHookService>.Instance);
        var page = new ScriptsPageViewModel(engine, hooks, store, adapter, state);

        return (page, hooks, store, mqtt, connectionPage, state);
    }

    [TestMethod]
    public void InitialLoadWithoutSavedState_SeedsStarterTemplateAndSavesCleanly()
    {
        var (page, _, _, _, _, state) = CreateSubject(initialState: null);

        Assert.HasCount(1, page.Items.Collection);
        Assert.IsNotNull(page.Items.SelectedItem);

        page.Items.SelectedItem.Name = "My Home Assistant Test";
        page.Items.SelectedItem.HookType = ScriptHookType.PayloadDecoder;
        page.Items.SelectedItem.TopicFilter = "home/+/raw";
        page.Items.SelectedItem.IsEnabled = true;

        var saved = ScriptsPageStateFactory.Create(page);
        Assert.HasCount(1, saved.Scripts);
        Assert.AreEqual("My Home Assistant Test", saved.Scripts[0].Name);
        Assert.AreEqual(ScriptHookType.PayloadDecoder, saved.Scripts[0].HookType);
        Assert.AreEqual("home/+/raw", saved.Scripts[0].TopicFilter);
        Assert.IsTrue(saved.Scripts[0].IsEnabled);

        var (reloadedPage, reloadedHooks, _, _, _, _) = CreateSubject(saved);
        Assert.HasCount(1, reloadedPage.Items.Collection);
        Assert.AreEqual("My Home Assistant Test", reloadedPage.Items.Collection[0].Name);
        Assert.HasCount(1, reloadedHooks.GetEnabledHooks(ScriptHookType.PayloadDecoder));
    }

    [TestMethod]
    public async Task AllBuiltInHookStarterTemplates_ExecuteSuccessfullyInTestSandbox()
    {
        var (page, _, store, _, _, _) = CreateSubject(new ScriptsPageState());

        // Test Template 1 (Binary Environmental Sensor Decoder)
        page.AddFromTemplate(ScriptTemplateLibrary.All[1]);
        var decoderItem = page.Items.SelectedItem!;
        await decoderItem.RunOrTestAsync();
        Assert.IsTrue(decoderItem.IsLastExecutionSuccess, decoderItem.TestPreviewOutput);
        StringAssert.Contains(decoderItem.TestPreviewOutput, "temperatureC");

        // Test Template 2 (Sequence & Timestamp Publish Pre-Processor)
        page.AddFromTemplate(ScriptTemplateLibrary.All[2]);
        var preProcItem = page.Items.SelectedItem!;
        await preProcItem.RunOrTestAsync();
        Assert.IsTrue(preProcItem.IsLastExecutionSuccess, preProcItem.TestPreviewOutput);
        StringAssert.Contains(preProcItem.TestPreviewOutput, "x-sequence");
        Assert.AreEqual(1, page.SessionStoreCount);

        // Test Template 3 (Stateful Smart Switch Auto-Responder)
        page.AddFromTemplate(ScriptTemplateLibrary.All[3]);
        var responderItem = page.Items.SelectedItem!;
        await responderItem.RunOrTestAsync();
        Assert.IsTrue(responderItem.IsLastExecutionSuccess, responderItem.TestPreviewOutput);
        StringAssert.Contains(responderItem.TestPreviewOutput, "\"power\": \"ON\"");

        page.ClearSessionStore();
        Assert.AreEqual(0, store.Count);
        Assert.AreEqual(0, page.SessionStoreCount);
    }

    [TestMethod]
    public async Task WorkflowStarterTemplate_ExecutesEndToEndAgainstFakeBroker()
    {
        var (page, _, _, mqtt, connectionPage, _) = CreateSubject(new ScriptsPageState());
        connectionPage.AddItem();
        connectionPage.Items.Collection[0].Name = "Home Assistant";

        mqtt.ConnectMessageStream();

        page.AddFromTemplate(ScriptTemplateLibrary.All[0]);
        var workflowItem = page.Items.SelectedItem!;

        var runTask = workflowItem.RunOrTestAsync();

        // Wait until the workflow connects, subscribes, and publishes the ping command
        await Eventually.WaitUntilAsync(() => mqtt.PublishedMessages.Count == 1, timeoutMs: 3000);

        mqtt.EmitMessage(new MqttApplicationMessageBuilder()
            .WithTopic("devices/demo/reply")
            .WithPayload(Encoding.UTF8.GetBytes("""{"pong":true}"""))
            .Build());

        await runTask;

        Assert.IsTrue(workflowItem.IsLastExecutionSuccess, workflowItem.ConsoleOutput);
        StringAssert.Contains(workflowItem.TestPreviewOutput, "\"pong\": true");
    }

    [TestMethod]
    public void ApiReference_AdaptsToHookModeFilterAndSavedProfiles_AndInsertsSnippets()
    {
        var (page, _, _, _, connectionPage, _) = CreateSubject(new ScriptsPageState());
        connectionPage.AddItem();
        connectionPage.Items.Collection[0].Name = "Home Assistant";

        page.AddItem();
        var item = page.Items.SelectedItem!;
        item.RefreshReferenceItems();

        StringAssert.Contains(item.ModeOverviewMarkdown, "Workflow Mode");
        Assert.IsTrue(item.HasSavedProfileItems);
        Assert.AreEqual("client.connect(\"Home Assistant\")", item.SavedProfileItems[0].Signature);

        string? insertedSnippet = null;
        item.InsertSnippetRequested += s => insertedSnippet = s;
        item.SavedProfileItems[0].Insert();
        Assert.AreEqual("await client.connect(\"Home Assistant\");", insertedSnippet);

        // Filtering narrows commands
        item.ReferenceFilterText = "waitForMessage";
        Assert.HasCount(1, item.ReferenceItems);
        StringAssert.Contains(item.ReferenceItems[0].Signature, "waitForMessage");

        // Switching to PayloadDecoder hides Workflow-only `client.connect` and updates Markdown overview
        item.ReferenceFilterText = string.Empty;
        item.HookType = ScriptHookType.PayloadDecoder;
        StringAssert.Contains(item.ModeOverviewMarkdown, "Payload Decoder Mode");
        Assert.IsFalse(item.HasSavedProfileItems);
    }
}
