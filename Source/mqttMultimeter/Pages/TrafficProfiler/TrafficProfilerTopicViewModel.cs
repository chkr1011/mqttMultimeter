using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.BrokerDashboard;
using ReactiveUI;

namespace mqttMultimeter.Pages.TrafficProfiler;

public sealed class TrafficProfilerTopicViewModel : BaseViewModel
{
    readonly TimeSeriesRingBuffer _rateBuffer = new(60);
    long _bucketMessages;

    public TrafficProfilerTopicViewModel(string topic)
    {
        Topic = topic ?? throw new ArgumentNullException(nameof(topic));
        HasTopicSmell = DetectTopicSmell(topic);
    }

    public string Topic { get; }

    public bool HasTopicSmell { get; }

    internal long LastUpdatedTick { get; private set; }

    public long MessageCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long TotalBytes
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TotalBytesFormatted));
            this.RaisePropertyChanged(nameof(AveragePayloadFormatted));
        }
    }

    public string TotalBytesFormatted => SysMetricParser.FormatBytes(TotalBytes);

    public string AveragePayloadFormatted =>
        MessageCount > 0 ? SysMetricParser.FormatBytes((double)TotalBytes / MessageCount) : "0 B";

    public double MessagesPerSecond
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(MessagesPerSecondFormatted));
        }
    }

    public string MessagesPerSecondFormatted =>
        MessagesPerSecond >= 0.05
            ? MessagesPerSecond.ToString("0.0", CultureInfo.InvariantCulture) + " /s"
            : "0 /s";

    public bool IsRateSpiking
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long RateSpikeCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasRateSpikes));
        }
    }

    public bool HasRateSpikes => RateSpikeCount > 0;

    public string? RateSpikeTooltip
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<ChartDataPoint> Points
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public TimeSeriesSnapshot GetSnapshot() => _rateBuffer.GetSnapshot();

    public void RecordMessage(int payloadBytes) => RecordBatch(1, Math.Max(0, payloadBytes));

    public void RecordBatch(long messages, long totalBytes, long tickNumber = 0)
    {
        if (messages <= 0)
        {
            return;
        }

        MessageCount += messages;
        TotalBytes += Math.Max(0, totalBytes);
        _bucketMessages += messages;

        if (tickNumber > 0)
        {
            LastUpdatedTick = tickNumber;
        }
    }

    public bool CommitBucket(DateTimeOffset timestamp, double elapsedSeconds)
    {
        var rate = elapsedSeconds > 0 ? _bucketMessages / elapsedSeconds : 0;
        _bucketMessages = 0;

        var isSpike = false;
        if (rate >= TrafficRateSpikeDetector.DefaultTopicMinSpikeRate)
        {
            var evaluation = TrafficRateSpikeDetector.Evaluate(
                rate,
                _rateBuffer.GetPoints(),
                minSpikeRate: TrafficRateSpikeDetector.DefaultTopicMinSpikeRate);

            isSpike = evaluation.IsSpike;
            if (isSpike)
            {
                RateSpikeCount++;
                RateSpikeTooltip = evaluation.Ratio > 0
                    ? $"Sudden rate spike: {rate.ToString("0.0", CultureInfo.InvariantCulture)} msg/s ({evaluation.Ratio.ToString("0.0", CultureInfo.InvariantCulture)}× baseline)"
                    : $"Sudden rate burst: {rate.ToString("0.0", CultureInfo.InvariantCulture)} msg/s";
            }
        }

        IsRateSpiking = isSpike;
        MessagesPerSecond = rate;
        _rateBuffer.Add(rate, timestamp);
        return isSpike;
    }

    public void RefreshSparklinePoints()
    {
        Points = _rateBuffer.GetPoints();
    }

    public static bool DetectTopicSmell(string topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return true;
        }

        return char.IsWhiteSpace(topic[0])
               || char.IsWhiteSpace(topic[^1])
               || topic.Contains("//", StringComparison.Ordinal);
    }
}
