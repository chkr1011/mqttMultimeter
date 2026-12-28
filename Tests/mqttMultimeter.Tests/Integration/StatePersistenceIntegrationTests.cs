using System.Threading.Tasks;
using Avalonia.Styling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Filtering;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Integration;

[TestClass]
public sealed class StatePersistenceIntegrationTests
{
    [TestMethod]
    public async Task AllStatefulPagesAndTheme_PersistToDiskAndReloadCleanly()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);

        // Session 1: configure theme, connection, publish, and subscription items.
        var state1 = StateService.CreateForDirectory(serializer, tempDir.Path);
        var mqtt1 = new FakeMqttClientService();
        var theme1 = new ThemeService(state1);
        var connections1 = new ConnectionPageViewModel(mqtt1, state1, exportService);
        var publish1 = new PublishPageViewModel(mqtt1, state1);
        var subscriptions1 = new SubscriptionsPageViewModel(mqtt1, state1);
        var inflight1 = new InflightPageViewModel(
            mqtt1,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance,
            subscriptions1,
            state1);

        theme1.SetTheme(ThemeVariant.Light);

        connections1.Items.Clear();
        connections1.AddItem();
        connections1.Items.SelectedItem!.Name = "Lab Broker";
        connections1.Items.SelectedItem.ServerOptions.Host = "lab.local";

        publish1.Items.Clear();
        publish1.AddItem();
        publish1.Items.SelectedItem!.Name = "Ping";
        publish1.Items.SelectedItem.Topic = "lab/ping";
        publish1.Items.SelectedItem.Payload = "hello";

        subscriptions1.Items.Clear();
        subscriptions1.AddItem();
        var sub = subscriptions1.Items.Collection[0];
        sub.Name = "Lab All";
        sub.Topic = "lab/#";
        sub.QualityOfServiceLevel.Value = MqttQualityOfServiceLevel.AtLeastOnce;
        sub.SelectColorTag("#2563EB");

        inflight1.ShowPublishedMessages = false;
        inflight1.TopicMatchMode = InflightTopicMatchMode.MqttWildcard;
        inflight1.FilterText = "lab/+/events";
        inflight1.SaveFilterPreset("Lab Events");

        await state1.Write();

        // Session 2: cold reload from the same state directory.
        var state2 = StateService.CreateForDirectory(serializer, tempDir.Path);
        var mqtt2 = new FakeMqttClientService();
        var theme2 = new ThemeService(state2);
        var connections2 = new ConnectionPageViewModel(mqtt2, state2, exportService);
        var publish2 = new PublishPageViewModel(mqtt2, state2);
        var subscriptions2 = new SubscriptionsPageViewModel(mqtt2, state2);
        var inflight2 = new InflightPageViewModel(
            mqtt2,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance,
            subscriptions2,
            state2);

        Assert.AreEqual(ThemeVariant.Light, theme2.CurrentTheme);
        Assert.HasCount(1, connections2.Items.Collection);
        Assert.AreEqual("Lab Broker", connections2.Items.Collection[0].Name);
        Assert.HasCount(1, publish2.Items.Collection);
        Assert.AreEqual("lab/ping", publish2.Items.Collection[0].Topic);
        Assert.HasCount(1, subscriptions2.Items.Collection);
        Assert.AreEqual("lab/#", subscriptions2.Items.Collection[0].Topic);
        Assert.AreEqual("#2563EB", subscriptions2.Items.Collection[0].ColorTag);
        Assert.IsFalse(inflight2.ShowPublishedMessages);
        Assert.HasCount(1, inflight2.FilterPresets);
        Assert.AreEqual("Lab Events", inflight2.FilterPresets[0].Name);
        Assert.AreEqual("lab/+/events", inflight2.FilterPresets[0].Criteria.TopicQuery);
        Assert.IsEmpty(state2.DamagedFiles);
    }
}
