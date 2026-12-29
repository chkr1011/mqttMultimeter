using mqttMultimeter.Services.Charting;

namespace mqttMultimeter.Pages.PayloadCharts.State;

public sealed class PayloadChartsPageState
{
    public const string Key = "PayloadChartsPage";

    public List<PayloadChartPreset> Charts { get; set; } = [];

    public List<PayloadChartPreset> Presets { get; set; } = [];
}

public sealed class PayloadChartPreset
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string? ConnectionName { get; set; }

    public int TimeWindowSeconds { get; set; } = 300;

    public int MaxSamplesPerSeries { get; set; } = 2_000;

    public bool UseNormalizedScaling { get; set; }

    public ChartInterpolationMode DefaultInterpolation { get; set; } = ChartInterpolationMode.Linear;

    public List<PayloadChartSeriesPreset> Series { get; set; } = [];
}

public sealed class PayloadChartSeriesPreset
{
    public string Topic { get; set; } = string.Empty;

    public string? JsonPath { get; set; }

    public string Label { get; set; } = string.Empty;

    public string ColorHex { get; set; } = "#2563EB";

    public ChartYAxis Axis { get; set; } = ChartYAxis.Left;

    public ChartInterpolationMode Interpolation { get; set; } = ChartInterpolationMode.Linear;

    public bool IsVisible { get; set; } = true;

    public bool IsDiscreteState { get; set; }
}
