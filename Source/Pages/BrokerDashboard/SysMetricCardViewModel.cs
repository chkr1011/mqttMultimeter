using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using ReactiveUI;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// ViewModel for a single compact KPI card displaying a formatted current value,
/// min/max summary, and a live <see cref="SparklineControl"/> series.
/// </summary>
public sealed class SysMetricCardViewModel : BaseViewModel
{
    readonly TimeSeriesRingBuffer _buffer;
    readonly Func<double, string> _valueFormatter;

    public SysMetricCardViewModel(
        string title,
        string subtitle,
        string? unit = null,
        Func<double, string>? valueFormatter = null,
        SparklineMode mode = SparklineMode.Area,
        int capacity = 120)
    {
        Title = title;
        Subtitle = subtitle;
        Unit = unit;
        Mode = mode;
        _valueFormatter = valueFormatter ?? SysMetricParser.FormatNumber;
        _buffer = new TimeSeriesRingBuffer(capacity);
    }

    public string Title { get; }

    public string Subtitle { get; }

    public string? Unit { get; }

    public SparklineMode Mode { get; }

    public bool HasData
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string FormattedValue
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string MinMaxSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Waiting for data…";

    public string? DeltaText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double LatestValue
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<ChartDataPoint> Points
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public void AddSample(double value, DateTimeOffset timestamp)
    {
        var hadData = HasData;
        var previous = LatestValue;

        _buffer.Add(value, timestamp);
        var snapshot = _buffer.GetSnapshot();
        if (!snapshot.HasData)
        {
            return;
        }

        HasData = true;
        LatestValue = snapshot.Latest;
        FormattedValue = FormatWithUnit(snapshot.Latest);
        MinMaxSummary = $"Min {_valueFormatter(snapshot.Min)} · Max {_valueFormatter(snapshot.Max)}";

        if (hadData)
        {
            var delta = snapshot.Latest - previous;
            if (Math.Abs(delta) >= 0.005)
            {
                var sign = delta > 0 ? "+" : string.Empty;
                DeltaText = $"{sign}{_valueFormatter(delta)}";
            }
            else
            {
                DeltaText = "±0";
            }
        }
        else
        {
            DeltaText = null;
        }

        Points = snapshot.Points;
    }

    public void Clear()
    {
        _buffer.Clear();
        HasData = false;
        LatestValue = 0;
        FormattedValue = "—";
        MinMaxSummary = "Waiting for data…";
        DeltaText = null;
        Points = [];
    }

    string FormatWithUnit(double value)
    {
        var formatted = _valueFormatter(value);
        return string.IsNullOrWhiteSpace(Unit)
            ? formatted
            : string.Format(CultureInfo.InvariantCulture, "{0} {1}", formatted, Unit);
    }
}
