using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;

namespace mqttMultimeter.Tests.Pages.PayloadCharts;

[TestClass]
public sealed class PayloadChartsPageViewModelTests
{
    [TestMethod]
    public void PlotTopic_SeedsHistoryAndAutoSteppedForBooleanState()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);

        var now = DateTime.UtcNow;
        var history = new List<(DateTime, byte[])>
        {
            (now.AddSeconds(-10), Encoding.UTF8.GetBytes("""{"temp": 20.5, "relay": "OFF"}""")),
            (now.AddSeconds(-5), Encoding.UTF8.GetBytes("""{"temp": 21.0, "relay": "ON"}"""))
        };

        var tempSeries = page.PlotTopic("home/env", "temp", history, PlottableFieldKind.Number, ChartYAxis.Left, activatePage: false);
        var relaySeries = page.PlotTopic("home/env", "relay", history, PlottableFieldKind.DiscreteState, ChartYAxis.Right, activatePage: false);

        Assert.AreEqual(2, page.Series.Count);
        Assert.AreEqual(2, tempSeries.SampleCount);
        Assert.AreEqual(ChartYAxis.Left, tempSeries.Axis);
        Assert.AreEqual(ChartInterpolationMode.Linear, tempSeries.Interpolation);

        Assert.AreEqual(2, relaySeries.SampleCount);
        Assert.AreEqual(ChartYAxis.Right, relaySeries.Axis);
        Assert.AreEqual(ChartInterpolationMode.Stepped, relaySeries.Interpolation);
        Assert.IsTrue(relaySeries.IsDiscreteState);
        Assert.AreEqual("ON (1)", relaySeries.LatestDisplay);
    }

    [TestMethod]
    public void PauseAndResume_BuffersIncomingSamplesWithoutLoss()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);

        var series = page.PlotTopic("sensors/temp", null, activatePage: false);
        var t0 = DateTimeOffset.UtcNow;

        page.IngestBatch([BuildMsg("sensors/temp", "20.0")], t0);
        Assert.AreEqual(1, page.RenderSeries[0].Points.Count);

        // Pause chart updates -> ingest two more samples -> render snapshot stays frozen at 1 point.
        page.IsPaused = true;
        page.IngestBatch([BuildMsg("sensors/temp", "21.0")], t0.AddSeconds(1));
        page.IngestBatch([BuildMsg("sensors/temp", "22.0")], t0.AddSeconds(2));

        Assert.AreEqual(3, series.SampleCount);
        Assert.AreEqual(1, page.RenderSeries[0].Points.Count);

        // Resume -> all 3 buffered samples are immediately rendered.
        page.IsPaused = false;
        Assert.AreEqual(3, page.RenderSeries[0].Points.Count);
    }

    [TestMethod]
    public void MaxSamplesPerSeries_EnforcesRingBufferCap()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance)
        {
            MaxSamplesPerSeries = 50
        };

        var series = page.PlotTopic("sensors/fast", null, activatePage: false);
        var t0 = DateTimeOffset.UtcNow;
        var batch = Enumerable.Range(0, 80)
            .Select(i => BuildMsg("sensors/fast", i.ToString()))
            .ToList();

        page.IngestBatch(batch, t0);

        Assert.AreEqual(50, series.SampleCount);
        Assert.AreEqual(50, page.RenderSeries[0].Points.Count);
    }

    [TestMethod]
    public async Task Presets_SaveLoadAndPersistAcrossStateService()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();

        var page1 = new PayloadChartsPageViewModel(
            mqtt,
            NullLogger<PayloadChartsPageViewModel>.Instance,
            state,
            () => "Prod Broker");

        page1.PlotTopic("factory/line1/temp", "value", null, PlottableFieldKind.Number, ChartYAxis.Left, activatePage: false);
        page1.PlotTopic("factory/line1/pressure", "bar", null, PlottableFieldKind.Number, ChartYAxis.Right, activatePage: false);
        page1.UseNormalizedScaling = true;
        page1.MaxSamplesPerSeries = 5_000;

        Assert.IsTrue(page1.SavePreset("Line 1 Overview"));
        Assert.AreEqual(1, page1.Presets.Count);
        Assert.AreEqual("Prod Broker", page1.Presets[0].ConnectionName);

        await state.Write();

        // Reload in a fresh ViewModel instance
        var page2 = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance, state);
        Assert.AreEqual(1, page2.Presets.Count);

        page2.LoadPreset(page2.Presets[0]);
        Assert.AreEqual(2, page2.Series.Count);
        Assert.IsTrue(page2.UseNormalizedScaling);
        Assert.AreEqual(5_000, page2.MaxSamplesPerSeries);
        Assert.AreEqual(ChartYAxis.Right, page2.Series[1].Axis);
    }

    [TestMethod]
    public void TopicExplorerItem_ScalarPlotsDirectlyAndJsonOpensTwoTabOverlayDialog()
    {
        var mqtt = new FakeMqttClientService();
        var explorer = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var plots = new List<PlotPayloadRequest>();
        explorer.PlotPayloadRequested += req => plots.Add(req);

        var scalarItem = new TopicExplorerItemViewModel(explorer, "home/temp");
        scalarItem.AddMessage(BuildMsg("home/temp", "21.4"));
        scalarItem.AddMessage(BuildMsg("home/temp", "22.1"));

        scalarItem.Plot();
        Assert.IsNull(explorer.OverlayContent);
        Assert.AreEqual(1, plots.Count);
        Assert.AreEqual("home/temp", plots[0].Topic);
        Assert.IsNull(plots[0].JsonPath);
        Assert.AreEqual(2, plots[0].SeedHistory?.Count);

        var jsonItem = new TopicExplorerItemViewModel(explorer, "home/env");
        jsonItem.AddMessage(BuildMsg("home/env", """{"temp":21.4,"hum":48,"relay":"ON"}"""));

        jsonItem.Plot();
        Assert.IsInstanceOfType<PlotPayloadDialogViewModel>(explorer.OverlayContent);
        var dialog = (PlotPayloadDialogViewModel)explorer.OverlayContent!;

        // Tab 1: Detected properties
        Assert.AreEqual(0, dialog.SelectedTabIndex);
        Assert.AreEqual(3, dialog.FilteredChoices.Count);
        dialog.PropertyFilterText = "hum";
        Assert.AreEqual(1, dialog.FilteredChoices.Count);
        dialog.PropertyFilterText = string.Empty;
        dialog.SelectAllVisible();
        dialog.ConfirmSelectedProperties();

        Assert.IsNull(explorer.OverlayContent);
        Assert.AreEqual(4, plots.Count);

        // Tab 2: Custom Json.NET JSONPath with live preview
        jsonItem.Plot();
        dialog = (PlotPayloadDialogViewModel)explorer.OverlayContent!;
        dialog.SelectedTabIndex = 1;
        dialog.CustomJsonPath = "$.temp";
        Assert.IsTrue(dialog.IsCustomPathMatched);
        dialog.CustomAxisIndex = 1;
        dialog.CustomSeriesLabel = "Living Room Temp";
        dialog.ConfirmPrimaryAction();

        Assert.IsNull(explorer.OverlayContent);
        Assert.AreEqual(5, plots.Count);
        Assert.AreEqual("$.temp", plots[4].JsonPath);
        Assert.AreEqual(ChartYAxis.Right, plots[4].Axis);
        Assert.AreEqual("Living Room Temp", plots[4].CustomLabel);
    }

    [TestMethod]
    public async Task InflightItem_PlotButtonOpensOverlayDialogForJsonPayload()
    {
        var mqtt = new FakeMqttClientService();
        var inflight = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance);
        var plots = new List<PlotPayloadRequest>();
        inflight.PlotPayloadRequested += req => plots.Add(req);

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);
        mqtt.EmitMessage(BuildMsg("tele/meter/STATE", """{"UptimeSec":120,"Heap":96}"""));
        await Eventually.WaitUntilAsync(() => inflight.Items.Count == 1);

        var item = inflight.Items[0];
        Assert.IsTrue(item.ShowPlotButton);

        item.PlotMessage();
        Assert.IsInstanceOfType<PlotPayloadDialogViewModel>(inflight.OverlayContent);

        var dialog = (PlotPayloadDialogViewModel)inflight.OverlayContent!;
        dialog.ConfirmSelectedProperties();

        Assert.IsNull(inflight.OverlayContent);
        Assert.AreEqual(1, plots.Count);
        Assert.AreEqual("tele/meter/STATE", plots[0].Topic);
        Assert.AreEqual("$.UptimeSec", plots[0].JsonPath);
    }

    static MqttApplicationMessage BuildMsg(string topic, string payload) =>
        new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .Build();
}
