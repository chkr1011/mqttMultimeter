namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Immutable point-in-time snapshot extracted from a <see cref="TimeSeriesRingBuffer"/>.
/// </summary>
public sealed class TimeSeriesSnapshot
{
    public TimeSeriesSnapshot(
        IReadOnlyList<ChartDataPoint> points,
        double min,
        double max,
        double average,
        double p95,
        double latest,
        long version)
    {
        Points = points ?? throw new ArgumentNullException(nameof(points));
        Min = min;
        Max = max;
        Average = average;
        P95 = p95;
        Latest = latest;
        Version = version;
    }

    public static readonly TimeSeriesSnapshot Empty = new([], 0, 0, 0, 0, 0, 0);

    public IReadOnlyList<ChartDataPoint> Points { get; }

    public int Count => Points.Count;

    public bool HasData => Points.Count > 0;

    public double Min { get; }

    public double Max { get; }

    public double Average { get; }

    public double P95 { get; }

    public double Latest { get; }

    public long Version { get; }
}
