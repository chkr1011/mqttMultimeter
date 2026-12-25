using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// Client-side live traffic profiler (Issue #143): measures message rate, byte throughput,
/// QoS breakdown, payload size distribution, anomaly indicators, and Top Topics with sparklines.
/// Works with any broker even when <c>$SYS/#</c> is disabled.
/// </summary>
public sealed class TrafficProfilerViewModel : BaseViewModel
{
    const int LargePayloadThresholdBytes = 64 * 1024;
    const int MaxLeaderboardTopics = 50;
    const int MaxTrackedTopics = 2_000;

    readonly IMqttClientService _mqttClientService;
    readonly ILogger _logger;
    readonly object _bucketGate = new();
    readonly Dictionary<string, (long Messages, long Bytes)> _pendingByTopic = new(StringComparer.Ordinal);
    readonly Dictionary<string, TrafficProfilerTopicViewModel> _topics = new(StringComparer.Ordinal);
    readonly TimeSeriesRingBuffer _payloadSizesBuffer = new(500);

    CompositeDisposable _streamCleanup = new();
    DispatcherTimer? _tickTimer;
    DateTimeOffset _lastTickTime = DateTimeOffset.UtcNow;

    long _bucketMessages;
    long _bucketBytes;
    long _bucketQos0;
    long _bucketQos1;
    long _bucketQos2;
    long _bucketRetained;
    long _bucketNonRetained;
    long _bucketDup;
    long _bucketLargePayloads;
    long _bucketTopicSmells;

    long _totalQos0;
    long _totalQos1;
    long _totalQos2;
    long _totalRetained;
    long _totalNonRetained;

    public TrafficProfilerViewModel(IMqttClientService mqttClientService, ILogger logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        MessagesRateCard = new SysMetricCardViewModel(
            "Traffic Rate",
            "Client-observed inbound message rate",
            unit: "msg/s",
            mode: SparklineMode.Area,
            accentIndex: 1,
            showAverageLine: true);

        BandwidthRateCard = new SysMetricCardViewModel(
            "Bandwidth",
            "Client-observed payload byte throughput",
            unit: "/s",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 5,
            showAverageLine: true);

        UniqueTopicsCard = new SysMetricCardViewModel(
            "Active Topics",
            "Distinct topics observed in this session",
            mode: SparklineMode.Line,
            accentIndex: 2);

        PayloadSizeCard = new SysMetricCardViewModel(
            "Avg Payload Size",
            "Rolling payload size distribution (recent 500 messages)",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 4);

        TogglePauseCommand = ReactiveCommand.Create(() =>
        {
            IsPaused = !IsPaused;
        });

        ResetCommand = ReactiveCommand.Create(Reset);

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;

        UpdateDistributionBars();
    }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> TogglePauseCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ResetCommand { get; }

    public event EventHandler? TickCompleted;

    public SysMetricCardViewModel MessagesRateCard { get; }

    public SysMetricCardViewModel BandwidthRateCard { get; }

    public SysMetricCardViewModel UniqueTopicsCard { get; }

    public SysMetricCardViewModel PayloadSizeCard { get; }

    public ObservableCollection<TrafficProfilerTopicViewModel> TopTopics { get; } = [];

    public TrafficProfilerTopicViewModel? SelectedTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsPaused
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PauseTooltip));
        }
    }

    public string PauseTooltip => IsPaused ? "Resume traffic profiling" : "Pause traffic profiling";

    public bool IncludeSysTopics
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long TotalMessages
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string TotalBytesFormatted
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "0 B";

    public long DupFlagCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasAnomalies));
        }
    }

    public long LargePayloadCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasAnomalies));
        }
    }

    public long TopicSmellCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasAnomalies));
        }
    }

    public bool HasAnomalies => DupFlagCount > 0 || LargePayloadCount > 0 || TopicSmellCount > 0;

    public string PayloadDistributionSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Min — · P95 — · Max —";

    public IReadOnlyList<SegmentedBarSegment> QosDistributionSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public IReadOnlyList<SegmentedBarSegment> RetainDistributionSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    long _totalBytes;

    public void Reset()
    {
        lock (_bucketGate)
        {
            _pendingByTopic.Clear();
            _bucketMessages = 0;
            _bucketBytes = 0;
            _bucketQos0 = 0;
            _bucketQos1 = 0;
            _bucketQos2 = 0;
            _bucketRetained = 0;
            _bucketNonRetained = 0;
            _bucketDup = 0;
            _bucketLargePayloads = 0;
            _bucketTopicSmells = 0;
        }

        _topics.Clear();
        SelectedTopic = null;
        TopTopics.Clear();
        _payloadSizesBuffer.Clear();

        MessagesRateCard.Clear();
        BandwidthRateCard.Clear();
        UniqueTopicsCard.Clear();
        PayloadSizeCard.Clear();

        TotalMessages = 0;
        _totalBytes = 0;
        TotalBytesFormatted = "0 B";
        _totalQos0 = 0;
        _totalQos1 = 0;
        _totalQos2 = 0;
        _totalRetained = 0;
        _totalNonRetained = 0;

        DupFlagCount = 0;
        LargePayloadCount = 0;
        TopicSmellCount = 0;
        PayloadDistributionSummary = "Min — · P95 — · Max —";
        UpdateDistributionBars();
    }

    /// <summary>
    /// Flushes accumulated per-second counters into charts and leaderboard.
    /// Exposed internally for deterministic unit testing.
    /// </summary>
    internal void FlushTick(DateTimeOffset? nowOverride = null, double? elapsedSecondsOverride = null)
    {
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        var elapsed = elapsedSecondsOverride ?? Math.Max(0.25, (now - _lastTickTime).TotalSeconds);
        _lastTickTime = now;

        if (IsPaused)
        {
            return;
        }

        long msgs;
        long bytes;
        long qos0;
        long qos1;
        long qos2;
        long retained;
        long nonRetained;
        long dup;
        long large;
        long smells;
        Dictionary<string, (long Messages, long Bytes)>? topicSnapshot = null;

        lock (_bucketGate)
        {
            msgs = _bucketMessages;
            bytes = _bucketBytes;
            qos0 = _bucketQos0;
            qos1 = _bucketQos1;
            qos2 = _bucketQos2;
            retained = _bucketRetained;
            nonRetained = _bucketNonRetained;
            dup = _bucketDup;
            large = _bucketLargePayloads;
            smells = _bucketTopicSmells;

            _bucketMessages = 0;
            _bucketBytes = 0;
            _bucketQos0 = 0;
            _bucketQos1 = 0;
            _bucketQos2 = 0;
            _bucketRetained = 0;
            _bucketNonRetained = 0;
            _bucketDup = 0;
            _bucketLargePayloads = 0;
            _bucketTopicSmells = 0;

            if (_pendingByTopic.Count > 0)
            {
                topicSnapshot = new Dictionary<string, (long Messages, long Bytes)>(_pendingByTopic, StringComparer.Ordinal);
                _pendingByTopic.Clear();
            }
        }

        if (msgs == 0 && TotalMessages == 0)
        {
            return;
        }

        TotalMessages += msgs;
        _totalBytes += bytes;
        TotalBytesFormatted = SysMetricParser.FormatBytes(_totalBytes);
        _totalQos0 += qos0;
        _totalQos1 += qos1;
        _totalQos2 += qos2;
        _totalRetained += retained;
        _totalNonRetained += nonRetained;

        DupFlagCount += dup;
        LargePayloadCount += large;
        TopicSmellCount += smells;

        MessagesRateCard.AddSample(msgs / elapsed, now);
        BandwidthRateCard.AddSample(bytes / elapsed, now);

        if (topicSnapshot is not null)
        {
            foreach (var (topic, stats) in topicSnapshot)
            {
                if (!_topics.TryGetValue(topic, out var vm))
                {
                    if (_topics.Count >= MaxTrackedTopics)
                    {
                        continue;
                    }

                    vm = new TrafficProfilerTopicViewModel(topic);
                    _topics[topic] = vm;
                }

                // Record aggregated count/bytes cleanly into the topic ViewModel.
                var avgBytes = stats.Messages > 0 ? (int)(stats.Bytes / stats.Messages) : 0;
                var remainder = stats.Messages > 0 ? (int)(stats.Bytes % stats.Messages) : 0;
                for (var i = 0; i < stats.Messages; i++)
                {
                    vm.RecordMessage(avgBytes + (i == 0 ? remainder : 0));
                }
            }
        }

        foreach (var topicVm in _topics.Values)
        {
            topicVm.CommitBucket(now, elapsed);
        }

        UniqueTopicsCard.AddSample(_topics.Count, now);

        var payloadSnapshot = _payloadSizesBuffer.GetSnapshot();
        if (payloadSnapshot.HasData)
        {
            PayloadSizeCard.AddSample(payloadSnapshot.Average, now);
            PayloadDistributionSummary =
                $"Min {SysMetricParser.FormatBytes(payloadSnapshot.Min)} · P95 {SysMetricParser.FormatBytes(payloadSnapshot.P95)} · Max {SysMetricParser.FormatBytes(payloadSnapshot.Max)}";
        }

        UpdateDistributionBars();
        RebuildLeaderboard();
        TickCompleted?.Invoke(this, EventArgs.Empty);
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        _lastTickTime = DateTimeOffset.UtcNow;

        // Aggregate directly on the stream thread so high throughput never stalls the UI thread.
        var sub = args.Stream.Subscribe(
            OnMessageReceivedOffThread,
            ex => _logger.LogError(ex, "Error in traffic profiler stream."));
        _streamCleanup.Add(sub);

        StopTimer();
        _tickTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _tickTimer.Tick += OnTickTimer;
        _tickTimer.Start();
    }

    void OnMessageStreamDisconnected()
    {
        StopTimer();
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        FlushTick();
    }

    void OnTickTimer(object? sender, EventArgs e) => FlushTick();

    void StopTimer()
    {
        if (_tickTimer is not null)
        {
            _tickTimer.Tick -= OnTickTimer;
            _tickTimer.Stop();
            _tickTimer = null;
        }
    }

    void OnMessageReceivedOffThread(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        if (IsPaused)
        {
            return;
        }

        var message = eventArgs.ApplicationMessage;
        var topic = message.Topic ?? string.Empty;
        if (!IncludeSysTopics && SysMetricParser.IsSysTopic(topic))
        {
            return;
        }

        var payloadBytes = (int)message.Payload.Length;
        _payloadSizesBuffer.Add(payloadBytes);

        lock (_bucketGate)
        {
            _bucketMessages++;
            _bucketBytes += payloadBytes;

            switch (message.QualityOfServiceLevel)
            {
                case MqttQualityOfServiceLevel.AtMostOnce:
                    _bucketQos0++;
                    break;
                case MqttQualityOfServiceLevel.AtLeastOnce:
                    _bucketQos1++;
                    break;
                case MqttQualityOfServiceLevel.ExactlyOnce:
                    _bucketQos2++;
                    break;
            }

            if (message.Retain)
            {
                _bucketRetained++;
            }
            else
            {
                _bucketNonRetained++;
            }

            if (message.Dup)
            {
                _bucketDup++;
            }

            if (payloadBytes > LargePayloadThresholdBytes)
            {
                _bucketLargePayloads++;
            }

            if (TrafficProfilerTopicViewModel.DetectTopicSmell(topic))
            {
                _bucketTopicSmells++;
            }

            if (_pendingByTopic.TryGetValue(topic, out var current))
            {
                _pendingByTopic[topic] = (current.Messages + 1, current.Bytes + payloadBytes);
            }
            else if (_pendingByTopic.Count < MaxTrackedTopics)
            {
                _pendingByTopic[topic] = (1, payloadBytes);
            }
        }
    }

    void UpdateDistributionBars()
    {
        QosDistributionSegments =
        [
            new SegmentedBarSegment($"QoS 0 ({SysMetricParser.FormatNumber(_totalQos0)})", _totalQos0, ResourceKey: "ChartSeries1Brush"),
            new SegmentedBarSegment($"QoS 1 ({SysMetricParser.FormatNumber(_totalQos1)})", _totalQos1, ResourceKey: "ChartSeries2Brush"),
            new SegmentedBarSegment($"QoS 2 ({SysMetricParser.FormatNumber(_totalQos2)})", _totalQos2, ResourceKey: "ChartSeries3Brush")
        ];

        RetainDistributionSegments =
        [
            new SegmentedBarSegment($"Live ({SysMetricParser.FormatNumber(_totalNonRetained)})", _totalNonRetained, ResourceKey: "ChartSeries5Brush"),
            new SegmentedBarSegment($"Retained ({SysMetricParser.FormatNumber(_totalRetained)})", _totalRetained, ResourceKey: "ChartSeries6Brush")
        ];
    }

    void RebuildLeaderboard()
    {
        var ranked = _topics.Values
            .OrderByDescending(t => t.MessageCount)
            .ThenByDescending(t => t.TotalBytes)
            .Take(MaxLeaderboardTopics)
            .ToList();

        var previousSelection = SelectedTopic;
        var rankedSet = new HashSet<TrafficProfilerTopicViewModel>(ranked);

        // Remove items no longer in the top N without clearing the collection.
        for (var i = TopTopics.Count - 1; i >= 0; i--)
        {
            if (!rankedSet.Contains(TopTopics[i]))
            {
                TopTopics.RemoveAt(i);
            }
        }

        // Synchronize order in-place so the DataGrid preserves row selection across live ticks.
        for (var targetIndex = 0; targetIndex < ranked.Count; targetIndex++)
        {
            var item = ranked[targetIndex];
            if (targetIndex < TopTopics.Count && ReferenceEquals(TopTopics[targetIndex], item))
            {
                continue;
            }

            var existingIndex = TopTopics.IndexOf(item);
            if (existingIndex >= 0)
            {
                TopTopics.Move(existingIndex, targetIndex);
            }
            else
            {
                TopTopics.Insert(targetIndex, item);
            }
        }

        if (previousSelection is not null && rankedSet.Contains(previousSelection))
        {
            SelectedTopic = previousSelection;
        }
    }
}
