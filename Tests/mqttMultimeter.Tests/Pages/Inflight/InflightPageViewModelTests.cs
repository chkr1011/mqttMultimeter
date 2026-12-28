using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Pages.Inflight;

[TestClass]
public sealed class InflightPageViewModelTests
{
    static (InflightPageViewModel Page, FakeMqttClientService Mqtt) CreateSubject(int maxUiItems = 100)
    {
        var mqtt = new FakeMqttClientService { MaxUiItems = maxUiItems };
        var page = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance);
        return (page, mqtt);
    }

    [TestMethod]
    public void StartStopRecording_TogglesRecordingFlag()
    {
        var (page, _) = CreateSubject();

        Assert.IsTrue(page.IsRecordingEnabled);
        page.StartStopRecording();
        Assert.IsFalse(page.IsRecordingEnabled);
        page.StartStopRecording();
        Assert.IsTrue(page.IsRecordingEnabled);
    }

    [TestMethod]
    public async Task ImportMessages_TrimsOldestItemsToMaxUiItems()
    {
        var (page, _) = CreateSubject(maxUiItems: 2);
        var messages = new List<InflightPageImportedMessage>();
        for (var i = 1; i <= 4; i++)
        {
            var msg = new MqttApplicationMessageBuilder().WithTopic($"topic/{i}").Build();
            messages.Add(new InflightPageImportedMessage(msg, DateTime.Now));
        }

        page.ImportMessages(messages);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 2500);

        Assert.HasCount(2, page.Items);
        Assert.AreEqual("topic/3", page.Items[0].Topic);
        Assert.AreEqual("topic/4", page.Items[1].Topic);
    }

    [TestMethod]
    public async Task ClearItems_EmptiesCollectionAndResetsSelection()
    {
        var (page, _) = CreateSubject();
        Assert.IsFalse(page.HasItems);
        Assert.AreEqual(0, page.ItemCount);

        var msg = new MqttApplicationMessageBuilder().WithTopic("topic/a").Build();
        page.ImportMessages([new InflightPageImportedMessage(msg, DateTime.Now)]);
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1, timeoutMs: 2500);
        Assert.IsTrue(page.HasItems);
        Assert.AreEqual(1, page.ItemCount);
        page.SelectedItem = page.Items[0];

        page.ClearItems();

        Assert.IsEmpty(page.Items);
        Assert.IsFalse(page.HasItems);
        Assert.AreEqual(0, page.ItemCount);
        Assert.IsNull(page.SelectedItem);
    }

    [TestMethod]
    public void ClearFilter_ResetsFilterTextAndHasFilterText()
    {
        var (page, _) = CreateSubject();
        Assert.IsFalse(page.HasFilterText);

        page.FilterText = "sensors/";
        Assert.IsTrue(page.HasFilterText);

        page.ClearFilter();
        Assert.IsFalse(page.HasFilterText);
        Assert.AreEqual(string.Empty, page.FilterText);
    }

    [TestMethod]
    public async Task NavigateToTopic_FiltersImmediatelySelectsLatestMatchingItemAndActivatesPage()
    {
        var (page, _) = CreateSubject();
        var activated = 0;
        page.ActivationRequested += (_, _) => activated++;

        page.ImportMessages(
        [
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/temp").WithPayload("20").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/humidity").WithPayload("50").Build(), DateTime.Now),
            new InflightPageImportedMessage(new MqttApplicationMessageBuilder().WithTopic("sensors/temp").WithPayload("21").Build(), DateTime.Now)
        ]);

        await Eventually.WaitUntilAsync(() => page.Items.Count == 3, timeoutMs: 2500);

        page.NavigateToTopic("sensors/temp");

        await Eventually.WaitUntilAsync(() => page.Items.Count == 2, timeoutMs: 500);

        Assert.AreEqual(1, activated);
        Assert.AreEqual("sensors/temp", page.FilterText);
        Assert.HasCount(2, page.Items);
        Assert.IsNotNull(page.SelectedItem);
        Assert.AreEqual("sensors/temp", page.SelectedItem.Topic);
        Assert.AreEqual(3, page.SelectedItem.Number);
    }
}
