using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using ReactiveUI;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// ViewModel for a single compact KPI card displaying a formatted current value,
/// min/max summary, optional 5m/15m load comparison, and a live <see cref="SparklineControl"/> series.
/// </summary>
public sealed class SysMetricCardViewModel : BaseViewModel
{
    readonly TimeSeriesRingBuffer _buffer;
    readonly TimeSeriesRingBuffer _secondaryBuffer;
    readonly Func<double, string> _valueFormatter;

    double? _fiveMinValue;
    double? _fifteenMinValue;

    public SysMetricCardViewModel(
        string title,
        string subtitle,
        string? unit = null,
        Func<double, string>? valueFormatter = null,
        SparklineMode mode = SparklineMode.Area,
        int accentIndex = 1,
        bool isPinnedCustom = false,
        bool showAverageLine = false,
        int capacity = 120)
    {
        Title = title;
        Subtitle = subtitle;
        Unit = unit;
        Mode = mode;
        AccentIndex = accentIndex;
        IsPinnedCustom = isPinnedCustom;
        ShowAverageLine = showAverageLine;
        _valueFormatter = valueFormatter ?? SysMetricParser.FormatNumber;
        _buffer = new TimeSeriesRingBuffer(capacity);
        _secondaryBuffer = new TimeSeriesRingBuffer(capacity);
    }

    public string Title { get; }

    public string Subtitle { get; }

    public string? Unit { get; }

    public SparklineMode Mode { get; }

    public int AccentIndex { get; }

    public bool IsPinnedCustom { get; }

    public bool ShowAverageLine { get; }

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

    public string? ComparisonSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? DeltaText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDeltaPositive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDeltaNegative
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

    public IReadOnlyList<ChartDataPoint> SecondaryPoints
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public string FormatValue(double value) => _valueFormatter(value);

    public TimeSeriesSnapshot GetSnapshot() => _buffer.GetSnapshot();

    public TimeSeriesSnapshot GetSecondarySnapshot() => _secondaryBuffer.GetSnapshot();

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
        MinMaxSummary = BuildMinMaxSummary(snapshot);

        if (hadData)
        {
            var delta = snapshot.Latest - previous;
            if (Math.Abs(delta) >= 0.005)
            {
                var sign = delta > 0 ? "+" : string.Empty;
                DeltaText = $"{sign}{_valueFormatter(delta)}";
                IsDeltaPositive = delta > 0;
                IsDeltaNegative = delta < 0;
            }
            else
            {
                DeltaText = "±0";
                IsDeltaPositive = false;
                IsDeltaNegative = false;
            }
        }
        else
        {
            DeltaText = null;
            IsDeltaPositive = false;
            IsDeltaNegative = false;
        }

        Points = snapshot.Points;
    }

    public void AddSecondarySample(double value, DateTimeOffset timestamp, bool isFiveMin = true)
    {
        if (isFiveMin)
        {
            _fiveMinValue = value;
            _secondaryBuffer.Add(value, timestamp);
            SecondaryPoints = _secondaryBuffer.GetSnapshot().Points;
        }
        else
        {
            _fifteenMinValue = value;
        }

        UpdateComparisonSummary();
    }

    public void SeedFromPoints(IReadOnlyList<ChartDataPoint> existingPoints)
    {
        ArgumentNullException.ThrowIfNull(existingPoints);

        foreach (var pt in existingPoints)
        {
            AddSample(pt.Value, pt.Timestamp);
        }
    }

    public void Clear()
    {
        _buffer.Clear();
        _secondaryBuffer.Clear();
        _fiveMinValue = null;
        _fifteenMinValue = null;

        HasData = false;
        LatestValue = 0;
        FormattedValue = "—";
        MinMaxSummary = "Waiting for data…";
        ComparisonSummary = null;
        DeltaText = null;
        IsDeltaPositive = false;
        IsDeltaNegative = false;
        Points = [];
        SecondaryPoints = [];
    }

    string BuildMinMaxSummary(TimeSeriesSnapshot snapshot)
    {
        var minStr = _valueFormatter(snapshot.Min);
        var maxStr = _valueFormatter(snapshot.Max);
        var span = snapshot.Max - snapshot.Min;

        if (minStr == maxStr && span > 0.0001)
        {
            return $"Min {minStr} · Δ {_valueFormatter(span)}";
        }

        return $"Min {minStr} · Max {maxStr}";
    }

    void UpdateComparisonSummary()
    {
        if (_fiveMinValue.HasValue && _fifteenMinValue.HasValue)
        {
            ComparisonSummary = $"5m {_valueFormatter(_fiveMinValue.Value)} · 15m {_valueFormatter(_fifteenMinValue.Value)}";
        }
        else if (_fiveMinValue.HasValue)
        {
            ComparisonSummary = $"5m {_valueFormatter(_fiveMinValue.Value)}";
        }
        else if (_fifteenMinValue.HasValue)
        {
            ComparisonSummary = $"15m {_valueFormatter(_fifteenMinValue.Value)}";
        }
        else
        {
            ComparisonSummary = null;
        }
    }

    string FormatWithUnit(double value)
    {
        var formatted = _valueFormatter(value);
        return string.IsNullOrWhiteSpace(Unit)
            ? formatted
            : string.Format(CultureInfo.InvariantCulture, "{0} {1}", formatted, Unit);
    }
}
