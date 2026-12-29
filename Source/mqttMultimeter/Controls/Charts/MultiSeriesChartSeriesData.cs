using Avalonia.Media;
using mqttMultimeter.Services.Charting;

namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Immutable render snapshot for a single series in <see cref="MultiSeriesChartControl"/>.
/// </summary>
public sealed record MultiSeriesChartSeriesData(
    string Id,
    string Label,
    Color Color,
    ChartYAxis Axis,
    ChartInterpolationMode Interpolation,
    IReadOnlyList<ChartDataPoint> Points,
    bool IsDiscreteState = false,
    Func<double, string>? ValueFormatter = null);
