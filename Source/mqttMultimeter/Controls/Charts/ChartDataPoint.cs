namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Represents a single timestamped numeric sample for time-series charting.
/// </summary>
public readonly record struct ChartDataPoint(DateTimeOffset Timestamp, double Value);
