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
    public void PlotTopic_CreatesChartSeedsHistoryAndAutoSteppedForBooleanState()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);

        var now = DateTime.UtcNow;
        var history = new List<(DateTime, byte[])>
        {
            (now.AddSeconds(-10), Encoding.UTF8.GetBytes("""{"temp": 20.5, "relay": "OFF"}""")),
            (now.AddSeconds(-5), Encoding.UTF8.GetBytes("""{"temp": 21.0, "relay": "ON"}"""))
        };

        var tempSeries = page.PlotTopic("home/env", "$.temp", history, PlottableFieldKind.Number, ChartYAxis.Left, activatePage: false);
        var relaySeries = page.PlotTopic("home/env", "$.relay", history, PlottableFieldKind.DiscreteState, ChartYAxis.Right, activatePage: false);

        Assert.AreEqual(1, page.Items.Collection.Count);
        var chart = page.Items.SelectedItem!;
        Assert.AreEqual("env", chart.Name);
        Assert.AreEqual(2, chart.Series.Count);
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
        var chart = page.Items.SelectedItem!;
        var t0 = DateTimeOffset.UtcNow;

        page.IngestBatch([BuildMsg("sensors/temp", "20.0")], t0);
        Assert.AreEqual(1, chart.RenderSeries[0].Points.Count);

        // Pause chart updates -> ingest two more samples -> render snapshot stays frozen at 1 point.
        chart.IsPaused = true;
        page.IngestBatch([BuildMsg("sensors/temp", "21.0")], t0.AddSeconds(1));
        page.IngestBatch([BuildMsg("sensors/temp", "22.0")], t0.AddSeconds(2));

        Assert.AreEqual(3, series.SampleCount);
        Assert.AreEqual(1, chart.RenderSeries[0].Points.Count);

        // Resume -> all 3 buffered samples are immediately rendered.
        chart.IsPaused = false;
        Assert.AreEqual(3, chart.RenderSeries[0].Points.Count);
    }

    [TestMethod]
    public void MaxSamplesPerSeries_EnforcesRingBufferCap()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);
        var chart = page.AddItem("Fast Sensor");
        chart.MaxSamplesPerSeries = 50;

        var series = page.PlotTopic("sensors/fast", null, activatePage: false);
        var t0 = DateTimeOffset.UtcNow;
        var batch = Enumerable.Range(0, 80)
            .Select(i => BuildMsg("sensors/fast", i.ToString()))
            .ToList();

        page.IngestBatch(batch, t0);

        Assert.AreEqual(50, series.SampleCount);
        Assert.AreEqual(50, chart.RenderSeries[0].Points.Count);
    }

    [TestMethod]
    public async Task MultipleCharts_IngestConcurrentlyAndPersistAcrossStateService()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();

        var page1 = new PayloadChartsPageViewModel(
            mqtt,
            NullLogger<PayloadChartsPageViewModel>.Instance,
            state,
            () => "Prod Broker");

        var chartA = page1.AddItem("Heating");
        chartA.PlotTopic("factory/line1/temp", "$.value", null, PlottableFieldKind.Number, ChartYAxis.Left);
        chartA.UseNormalizedScaling = true;
        chartA.MaxSamplesPerSeries = 5_000;

        var chartB = page1.AddItem("Power");
        chartB.PlotTopic("factory/line1/power", "$.watt", null, PlottableFieldKind.Number, ChartYAxis.Right);

        // Both charts ingest simultaneously even when only chartB is selected.
        var t0 = DateTimeOffset.UtcNow;
        page1.IngestBatch(
        [
            BuildMsg("factory/line1/temp", """{"value": 42.5}"""),
            BuildMsg("factory/line1/power", """{"watt": 1350}""")
        ], t0);

        Assert.AreEqual(1, chartA.Series[0].SampleCount);
        Assert.AreEqual(1, chartB.Series[0].SampleCount);

        var duplicated = page1.DuplicateItem(chartA);
        Assert.AreEqual("Heating (Copy)", duplicated.Name);
        Assert.AreEqual(3, page1.Items.Collection.Count);

        await state.Write();

        // Reload in a fresh ViewModel instance
        var page2 = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance, state);
        Assert.AreEqual(3, page2.Items.Collection.Count);
        Assert.AreEqual("Heating", page2.Items.Collection[0].Name);
        Assert.AreEqual("1 series", page2.Items.Collection[0].Subtitle);
        Assert.IsTrue(page2.Items.Collection[0].IsDisconnected);
        Assert.IsFalse(page2.Items.Collection[0].IsLiveRecording);

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);
        Assert.IsTrue(page2.Items.Collection[0].IsLiveRecording);
        Assert.IsFalse(page2.Items.Collection[0].IsDisconnected);
        page2.Items.Collection[0].IsPaused = true;
        Assert.IsFalse(page2.Items.Collection[0].IsLiveRecording);
        Assert.IsTrue(page2.Items.Collection[0].IsLivePaused);
        Assert.IsTrue(page2.Items.Collection[0].UseNormalizedScaling);
        Assert.AreEqual(5_000, page2.Items.Collection[0].MaxSamplesPerSeries);
        Assert.AreEqual("Power", page2.Items.Collection[1].Name);
        Assert.AreEqual(ChartYAxis.Right, page2.Items.Collection[1].Series[0].Axis);
    }

    [TestMethod]
    public void TopicExplorerItem_AlwaysKeepsFirstMessageSelectedAndOpensOverlayForJson()
    {
        var mqtt = new FakeMqttClientService();
        var explorer = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var plots = new List<PlotPayloadRequest>();
        explorer.PlotPayloadRequested += req => plots.Add(req);

        var scalarItem = new TopicExplorerItemViewModel(explorer, "home/temp");
        scalarItem.AddMessage(BuildMsg("home/temp", "21.4"));
        scalarItem.AddMessage(BuildMsg("home/temp", "22.1"));

        // Attempting to clear selection while messages exist falls back to first message.
        Assert.AreSame(scalarItem.Messages[0], scalarItem.SelectedMessage);
        scalarItem.SelectedMessage = null;
        Assert.AreSame(scalarItem.Messages[0], scalarItem.SelectedMessage);

        scalarItem.Plot();
        Assert.IsInstanceOfType<PlotPayloadDialogViewModel>(explorer.OverlayContent);
        var scalarDialog = (PlotPayloadDialogViewModel)explorer.OverlayContent!;
        Assert.IsTrue(scalarDialog.IsCreatingNewChart);
        scalarDialog.ConfirmPrimaryAction();
        Assert.IsNull(explorer.OverlayContent);
        Assert.AreEqual(1, plots.Count);
        Assert.AreEqual("home/temp", plots[0].Topic);
        Assert.IsNull(plots[0].JsonPath);
        Assert.AreEqual(2, plots[0].SeedHistory?.Count);
        Assert.AreEqual(2, plots[0].SeedMessages?.Count);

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
    public async Task InflightItem_SelectionUpdatesDetailVisibilityAndPlotOpensOverlay()
    {
        var mqtt = new FakeMqttClientService();
        var inflight = new InflightPageViewModel(
            mqtt,
            new InflightPageItemExportService(),
            NullLogger<InflightPageViewModel>.Instance);
        var plots = new List<PlotPayloadRequest>();
        inflight.PlotPayloadRequested += req => plots.Add(req);

        Assert.IsTrue(inflight.ShowEmptyDetailState);
        Assert.IsFalse(inflight.ShowNormalDetailView);

        mqtt.ConnectMessageStream(bufferMs: 10, maxUiItems: 100);
        mqtt.EmitMessage(BuildMsg("tele/meter/STATE", """{"UptimeSec":120,"Heap":96}"""));
        await Eventually.WaitUntilAsync(() => inflight.Items.Count == 1);

        var item = inflight.Items[0];
        inflight.SelectedItem = item;
        Assert.IsFalse(inflight.ShowEmptyDetailState);
        Assert.IsTrue(inflight.ShowNormalDetailView);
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

    [TestMethod]
    public void PlotPayloadDialog_SelectsExistingChartOrCreatesSingleNewChartForMultiSelect()
    {
        var mqtt = new FakeMqttClientService();
        var chartsPage = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);
        var existingChart = chartsPage.AddItem("Existing Telemetry");

        var (options, selectedId) = chartsPage.GetTargetChartOptions();
        var samplePayload = Encoding.UTF8.GetBytes("""{"temp":21.5,"hum":52}""");

        // Case 1: Defaults to currently selected existing chart and adds series to it.
        var dialog1 = new PlotPayloadDialogViewModel(
            "home/env",
            samplePayload,
            [],
            requests =>
            {
                foreach (var req in requests)
                {
                    chartsPage.PlotTopic(req);
                }
            },
            () => { },
            options,
            selectedId);

        Assert.IsFalse(dialog1.IsCreatingNewChart);
        Assert.AreEqual(existingChart.Id, dialog1.SelectedTargetChart.ChartId);
        dialog1.ConfirmSelectedProperties();
        Assert.AreEqual(1, chartsPage.Items.Collection.Count);
        Assert.AreEqual(1, existingChart.Series.Count);

        // Case 2: Switch to "+ Create new chart…", select all properties -> creates ONE new chart with both series.
        (options, selectedId) = chartsPage.GetTargetChartOptions();
        var dialog2 = new PlotPayloadDialogViewModel(
            "home/env",
            samplePayload,
            [],
            requests =>
            {
                foreach (var req in requests)
                {
                    chartsPage.PlotTopic(req);
                }
            },
            () => { },
            options,
            selectedId);

        dialog2.SelectedTargetChart = dialog2.TargetChartOptions[^1];
        Assert.IsTrue(dialog2.IsCreatingNewChart);
        dialog2.NewChartName = "Living Room";
        dialog2.SelectAllVisible();
        dialog2.ConfirmSelectedProperties();

        Assert.AreEqual(2, chartsPage.Items.Collection.Count);
        var created = chartsPage.Items.SelectedItem!;
        Assert.AreEqual("Living Room", created.Name);
        Assert.AreEqual(2, created.Series.Count);
    }

    [TestMethod]
    public void SeriesColorPicker_UpdatesSwatchHexAndHslComponents()
    {
        var series = new PayloadChartSeriesViewModel(
            "sensors/temp",
            null,
            "Temp",
            "#2563EB",
            ChartYAxis.Left,
            ChartInterpolationMode.Linear,
            500);

        var configChangedCount = 0;
        series.VisualConfigChanged += () => configChangedCount++;

        // Pick a preset swatch
        series.SelectColor("#E11D48");
        Assert.AreEqual("#E11D48", series.ColorHex);
        Assert.AreEqual("#E11D48", series.EditableColorHex);
        Assert.IsFalse(series.HasInvalidCustomColor);
        Assert.AreEqual(1, configChangedCount);

        // Invalid hex marks error without corrupting ColorHex
        series.EditableColorHex = "not-a-color";
        Assert.IsTrue(series.HasInvalidCustomColor);
        Assert.AreEqual("#E11D48", series.ColorHex);

        // Valid 3-char hex normalizes to #RRGGBB
        series.EditableColorHex = "#0f0";
        Assert.IsFalse(series.HasInvalidCustomColor);
        Assert.AreEqual("#00FF00", series.ColorHex);

        // Adjusting HSL updates ColorHex
        series.ColorHue = 240;
        series.ColorSaturation = 100;
        series.ColorLightness = 50;
        Assert.AreEqual("#0000FF", series.ColorHex);
    }

    [TestMethod]
    public void ChartMessages_RecordsLiveAndSeededMessagesWithUserPropertiesAndPointLookup()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);

        var t0 = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var msg0 = new MqttApplicationMessageBuilder()
            .WithTopic("factory/pump")
            .WithPayload(Encoding.UTF8.GetBytes("""{"temp":40.0,"rpm":1200}"""))
            .WithUserProperty("unit", Encoding.UTF8.GetBytes("C"))
            .WithUserProperty("sensor", Encoding.UTF8.GetBytes("pt100"))
            .Build();
        var msg1 = new MqttApplicationMessageBuilder()
            .WithTopic("factory/pump")
            .WithPayload(Encoding.UTF8.GetBytes("""{"temp":45.5,"rpm":1500}"""))
            .WithUserProperty("unit", Encoding.UTF8.GetBytes("C"))
            .WithUserProperty("alarm", Encoding.UTF8.GetBytes("high"))
            .Build();

        // Seed two series from the same topic/messages -> should not duplicate messages.
        var tempSeries = page.PlotTopic(
            "factory/pump",
            "$.temp",
            seedHistory: null,
            hintKind: PlottableFieldKind.Number,
            axis: ChartYAxis.Left,
            activatePage: false,
            seedMessages: [(t0.UtcDateTime, msg0)]);
        page.PlotTopic(
            "factory/pump",
            "$.rpm",
            seedHistory: null,
            hintKind: PlottableFieldKind.Number,
            axis: ChartYAxis.Right,
            activatePage: false,
            seedMessages: [(t0.UtcDateTime, msg0)]);

        var chart = page.Items.SelectedItem!;
        Assert.IsFalse(chart.ShowMessagesPane);
        Assert.AreEqual(1, chart.Messages.Count);
        Assert.AreEqual(2, chart.Messages[0].UserPropertyCount);
        Assert.IsTrue(chart.Messages[0].HasUserProperties);
        Assert.AreEqual(2, chart.Messages[0].InflightItem.UserProperties.Items.Count);

        // Live ingestion of a message matching 2 series adds ONE message entry and selects it (TrackLatestMessage = true).
        page.IngestBatch([msg1], t0.AddSeconds(5));
        Assert.AreEqual(2, chart.Messages.Count);
        Assert.AreSame(chart.Messages[1], chart.SelectedMessage);

        // Clicking the first data point jumps back to msg0, opens the Messages pane, and disables TrackLatestMessage.
        chart.SelectMessageForDataPoint(tempSeries.Id, t0);
        Assert.IsTrue(chart.ShowMessagesPane);
        Assert.IsFalse(chart.TrackLatestMessage);
        Assert.AreSame(chart.Messages[0], chart.SelectedMessage);
        Assert.AreEqual("pt100", chart.SelectedMessage!.InflightItem.UserProperties.Items[1].Value);

        // Clearing data clears messages too.
        chart.ClearAllData();
        Assert.AreEqual(0, chart.Messages.Count);
        Assert.IsNull(chart.SelectedMessage);
    }

    [TestMethod]
    public void SeriesEditAndMismatch_PreservesSamplesOnRenameReevaluatesOnJsonPathAndTracksUnmatched()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);
        var chart = page.AddItem("Sensors");

        // Intentional typo in JSONPath -> incoming messages increment UnmatchedMessageCount.
        var series = chart.AddOrGetSeries("lab/env", "$.temprature", "Temp", ChartYAxis.Left, ChartInterpolationMode.Linear, false);
        var t0 = DateTimeOffset.UtcNow.AddSeconds(-20);
        page.IngestBatch(
        [
            (t0, BuildMsg("lab/env", """{"temperature": 21.5}""")),
            (t0.AddSeconds(5), BuildMsg("lab/env", """{"temperature": 22.0}"""))
        ]);

        Assert.AreEqual(0, series.SampleCount);
        Assert.AreEqual(2, series.UnmatchedMessageCount);
        Assert.IsTrue(series.HasUnmatchedMessages);
        Assert.AreEqual(2, chart.Messages.Count);

        // Fix JSONPath via edit flow -> re-evaluates recorded chart messages immediately!
        chart.PrepareSeriesEdit(series);
        series.EditJsonPath = "$.temperature";
        Assert.IsTrue(series.IsEditJsonPathMatched);
        series.EditLabel = "Lab Temp (°C)";
        chart.ApplySeriesEdit(series);

        Assert.AreEqual("Lab Temp (°C)", series.Label);
        Assert.AreEqual("$.temperature", series.JsonPath);
        Assert.AreEqual(2, series.SampleCount);
        Assert.AreEqual(0, series.UnmatchedMessageCount);
        Assert.IsFalse(series.HasUnmatchedMessages);

        // Rename only -> preserves existing samples without clearing buffer.
        chart.PrepareSeriesEdit(series);
        series.EditLabel = "Renamed Temp";
        chart.ApplySeriesEdit(series);
        Assert.AreEqual("Renamed Temp", series.Label);
        Assert.AreEqual(2, series.SampleCount);
    }

    [TestMethod]
    public void ChartMessageTopicFilter_FiltersMultiTopicHistoryAndResetsOnPointClick()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);
        var chart = page.AddItem("Multi");

        var s1 = chart.PlotTopic("room/a", null);
        chart.PlotTopic("room/b", null);

        var t0 = DateTimeOffset.UtcNow.AddSeconds(-10);
        page.IngestBatch(
        [
            (t0, BuildMsg("room/a", "10")),
            (t0.AddSeconds(2), BuildMsg("room/b", "20")),
            (t0.AddSeconds(4), BuildMsg("room/a", "12"))
        ]);

        Assert.IsTrue(chart.HasMultipleMessageTopics);
        Assert.AreEqual(3, chart.FilteredMessages.Count);
        Assert.AreEqual(t0.AddSeconds(4), chart.SelectedMessageTimestamp);

        // Filter to room/b only
        chart.SelectedMessageTopicFilter = "room/b";
        Assert.AreEqual(1, chart.FilteredMessages.Count);
        Assert.AreEqual("room/b", chart.SelectedMessage!.Topic);

        // Clicking a data point on room/a resets filter to All topics and selects that exact message.
        chart.SelectMessageForDataPoint(s1.Id, t0);
        Assert.AreEqual(PayloadChartItemViewModel.AllTopicsFilter, chart.SelectedMessageTopicFilter);
        Assert.AreEqual(3, chart.FilteredMessages.Count);
        Assert.AreEqual(t0, chart.SelectedMessageTimestamp);
    }

    [TestMethod]
    public void PlotTopic_AutoSwitchesTimeWindowToAllWhenSeededHistoryExceedsWindow()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PayloadChartsPageViewModel(mqtt, NullLogger<PayloadChartsPageViewModel>.Instance);

        var oldStart = DateTime.UtcNow.AddMinutes(-30);
        var history = new List<(DateTime, byte[])>
        {
            (oldStart, Encoding.UTF8.GetBytes("10.0")),
            (oldStart.AddMinutes(10), Encoding.UTF8.GetBytes("12.5"))
        };

        page.PlotTopic("archive/sensor", null, history, PlottableFieldKind.Number, ChartYAxis.Left, activatePage: false);
        var chart = page.Items.SelectedItem!;

        // Default 5 min window would hide 20-30 min old seeded data -> automatically switched to "All" (Window == null).
        Assert.IsNull(chart.RollingWindow);
    }

    static MqttApplicationMessage BuildMsg(string topic, string payload) =>
        new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .Build();
}
