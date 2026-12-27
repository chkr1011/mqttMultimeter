using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using ReactiveUI;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// Represents a single raw <c>$SYS/...</c> topic row in the broker telemetry table,
/// including a compact inline sparkline whenever the payload is numeric.
/// </summary>
public sealed class SysRawMetricViewModel : BaseViewModel
{
    readonly TimeSeriesRingBuffer _buffer = new(120);

    public SysRawMetricViewModel(string topic)
    {
        Topic = topic ?? throw new ArgumentNullException(nameof(topic));
    }

    public string Topic { get; }

    public string CurrentValue
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public long UpdateCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public DateTimeOffset LastUpdated
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string LastUpdatedDisplay => LastUpdated.ToLocalTime().ToString("HH:mm:ss");

    public bool HasNumericHistory
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsPinned
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<ChartDataPoint> Points
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public TimeSeriesSnapshot GetSnapshot() => _buffer.GetSnapshot();

    public void Update(string payload, DateTimeOffset timestamp)
    {
        CurrentValue = payload;
        UpdateCount++;
        LastUpdated = timestamp;
        this.RaisePropertyChanged(nameof(LastUpdatedDisplay));

        if (SysMetricParser.TryParseNumericPayload(payload, out var numericValue))
        {
            _buffer.Add(numericValue, timestamp);
            HasNumericHistory = true;
            Points = _buffer.GetSnapshot().Points;
        }
    }
}
