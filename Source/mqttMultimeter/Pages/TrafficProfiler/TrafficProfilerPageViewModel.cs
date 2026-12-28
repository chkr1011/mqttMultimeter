using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Disposables;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Extensions;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.TrafficProfiler;

public sealed class TrafficProfilerPageViewModel : BasePageViewModel
{
    const int LargePayloadThresholdBytes = 64 * 1024;
    const int MaxLeaderboardTopics = 50;
    public const int DefaultMaxTrackedTopics = 2_000;
    const int MinMaxTrackedTopics = 100;
    const int MaxMaxTrackedTopics = 50_000;
    const int TopicLimitIncrement = 2_000;

    readonly IMqttClientService _mqttClientService;
    readonly ILogger<TrafficProfilerPageViewModel> _logger;
    readonly SysMetricDetailCoordinator _detailCoordinator = new();
    readonly TrafficBucketAccumulator _accumulator = new(DefaultMaxTrackedTopics, LargePayloadThresholdBytes);
    readonly Dictionary<string, TrafficProfilerTopicViewModel> _topics = new(StringComparer.Ordinal);

    CompositeDisposable _streamCleanup = new();
    DispatcherTimer? _tickTimer;
    DateTimeOffset _lastTickTime = DateTimeOffset.UtcNow;
    string? _lastBrokerKey;
    long _tickNumber;

    long _totalBytes;
    long _totalQos0;
    long _totalQos1;
    long _totalQos2;
    long _totalRetained;
    long _totalNonRetained;

    public TrafficProfilerPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<TrafficProfilerPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _detailCoordinator.ActiveDetailChanged += (_, _) => this.RaisePropertyChanged(nameof(ActiveDetail));
        _detailCoordinator.DetachDetailWindowRequested += detail => DetachDetailWindowRequested?.Invoke(detail);

        MessagesRateCard = new SysMetricCardViewModel(
            "Inbound Rate",
            "Client-observed inbound message rate",
            unit: "msg/s",
            mode: SparklineMode.Area,
            accentIndex: 1,
            showAverageLine: true);

        OutboundMessagesRateCard = new SysMetricCardViewModel(
            "Outbound Rate",
            "Client-observed outbound message rate",
            unit: "msg/s",
            mode: SparklineMode.Area,
            accentIndex: 3,
            showAverageLine: true);

        BandwidthRateCard = new SysMetricCardViewModel(
            "Bandwidth",
            "Client-observed inbound and outbound payload throughput",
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
            "Avg Payload",
            "Rolling inbound payload size distribution (recent 500 messages)",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 4);

        TogglePauseCommand = ReactiveCommand.Create(() => { IsPaused = !IsPaused; });
        ResetCommand = ReactiveCommand.Create(Reset);
        IncreaseTopicLimitCommand = ReactiveCommand.Create(IncreaseTopicLimit);

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
        _mqttClientService.MessagePublished += OnMessagePublishedOffThread;

        UpdateDistributionBars();
    }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> TogglePauseCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ResetCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> IncreaseTopicLimitCommand { get; }

    public event EventHandler? TickCompleted;

    public event Action<SysMetricDetailViewModel>? DetachDetailWindowRequested;

    public event Action<string>? NavigateToTopicExplorerRequested;

    public event Action<string>? NavigateToInflightRequested;

    public SysMetricCardViewModel MessagesRateCard { get; }

    public SysMetricCardViewModel OutboundMessagesRateCard { get; }

    public SysMetricCardViewModel BandwidthRateCard { get; }

    public SysMetricCardViewModel UniqueTopicsCard { get; }

    public SysMetricCardViewModel PayloadSizeCard { get; }

    public SysMetricDetailViewModel? ActiveDetail => _detailCoordinator.ActiveDetail;

    public IReadOnlyList<SysMetricDetailViewModel> DetachedDetails => _detailCoordinator.DetachedDetails;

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

    public int MaxTrackedTopics
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, MinMaxTrackedTopics, MaxMaxTrackedTopics);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            _accumulator.SetMaxTrackedTopics(clamped);
            if (_topics.Count < clamped)
            {
                IsTopicLimitReached = false;
            }

            this.RaisePropertyChanged(nameof(CanIncreaseTopicLimit));
            this.RaisePropertyChanged(nameof(TopicLimitWarningText));
        }
    } = DefaultMaxTrackedTopics;

    public bool CanIncreaseTopicLimit => MaxTrackedTopics < MaxMaxTrackedTopics;

    public bool IsTopicLimitReached
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TopicLimitWarningText));
        }
    }

    public long EvictedTopicsCount
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TopicLimitWarningText));
        }
    }

    public string TopicLimitWarningText => EvictedTopicsCount > 0
        ? $"Tracking cap reached ({MaxTrackedTopics:N0} topics; {EvictedTopicsCount:N0} lower-volume topics evicted). Busier topics still enter the leaderboard."
        : $"Tracking cap reached ({MaxTrackedTopics:N0} topics). Lower-volume topics are evicted so busier topics still enter the leaderboard.";

    public void IncreaseTopicLimit()
    {
        MaxTrackedTopics = Math.Min(MaxMaxTrackedTopics, MaxTrackedTopics + TopicLimitIncrement);
    }

    public long TotalInboundMessages
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long TotalOutboundMessages
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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

    public long RateSpikeCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasRateSpikes));
            this.RaisePropertyChanged(nameof(HasAnomalies));
        }
    }

    public bool HasRateSpikes => RateSpikeCount > 0;

    public bool IsRateSpikeActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? LastRateSpikeSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long DupFlagCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasDupFlags));
            this.RaisePropertyChanged(nameof(HasAnomalies));
        }
    }

    public bool HasDupFlags => DupFlagCount > 0;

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

    public bool HasAnomalies => DupFlagCount > 0 || LargePayloadCount > 0 || TopicSmellCount > 0 || RateSpikeCount > 0;

    public string PayloadDistributionSummary
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Min — · P95 — · Max —";

    public IReadOnlyList<SegmentedBarSegment> DirectionDistributionSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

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

    public void OpenCardDetail(SysMetricCardViewModel card) => _detailCoordinator.OpenCardDetail(card);

    public void OpenTrafficTopicDetail(TrafficProfilerTopicViewModel topic) =>
        _detailCoordinator.OpenTrafficTopicDetail(
            topic,
            t => NavigateToTopicExplorerRequested?.Invoke(t),
            t => NavigateToInflightRequested?.Invoke(t));

    public void DetachDetail(SysMetricDetailViewModel detail) => _detailCoordinator.DetachDetail(detail);

    public void RemoveDetachedDetail(SysMetricDetailViewModel detail) => _detailCoordinator.RemoveDetachedDetail(detail);

    public void CloseDetail() => _detailCoordinator.CloseDetail();

    public void InspectTopicInExplorer(TrafficProfilerTopicViewModel? topic)
    {
        if (topic is not null && !string.IsNullOrWhiteSpace(topic.Topic))
        {
            NavigateToTopicExplorerRequested?.Invoke(topic.Topic);
        }
    }

    public void InspectTopicInInflight(TrafficProfilerTopicViewModel? topic)
    {
        if (topic is not null && !string.IsNullOrWhiteSpace(topic.Topic))
        {
            NavigateToInflightRequested?.Invoke(topic.Topic);
        }
    }

    public void Reset()
    {
        _accumulator.Clear();
        _topics.Clear();
        SelectedTopic = null;
        TopTopics.Clear();

        MessagesRateCard.Clear();
        OutboundMessagesRateCard.Clear();
        BandwidthRateCard.Clear();
        UniqueTopicsCard.Clear();
        PayloadSizeCard.Clear();

        TotalInboundMessages = 0;
        TotalOutboundMessages = 0;
        TotalMessages = 0;
        _totalBytes = 0;
        TotalBytesFormatted = "0 B";
        _totalQos0 = 0;
        _totalQos1 = 0;
        _totalQos2 = 0;
        _totalRetained = 0;
        _totalNonRetained = 0;

        RateSpikeCount = 0;
        IsRateSpikeActive = false;
        LastRateSpikeSummary = null;
        DupFlagCount = 0;
        LargePayloadCount = 0;
        TopicSmellCount = 0;
        IsTopicLimitReached = false;
        EvictedTopicsCount = 0;
        _tickNumber = 0;
        PayloadDistributionSummary = "Min — · P95 — · Max —";
        _detailCoordinator.CloseDetail();
        UpdateDistributionBars();
        _detailCoordinator.RefreshOpenDetails();
        TickCompleted?.Invoke(this, EventArgs.Empty);
    }

    internal void FlushTick(DateTimeOffset? nowOverride = null, double? elapsedSecondsOverride = null)
    {
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        var elapsed = elapsedSecondsOverride ?? Math.Max(0.25, (now - _lastTickTime).TotalSeconds);
        _lastTickTime = now;

        if (IsPaused)
        {
            return;
        }

        var bucket = _accumulator.Drain();
        if (bucket.Messages == 0 && bucket.OutboundMessages == 0 && TotalMessages == 0)
        {
            return;
        }

        TotalInboundMessages += bucket.Messages;
        TotalOutboundMessages += bucket.OutboundMessages;
        TotalMessages = TotalInboundMessages + TotalOutboundMessages;
        _totalBytes += bucket.Bytes + bucket.OutboundBytes;
        TotalBytesFormatted = SysMetricParser.FormatBytes(_totalBytes);
        _totalQos0 += bucket.Qos0;
        _totalQos1 += bucket.Qos1;
        _totalQos2 += bucket.Qos2;
        _totalRetained += bucket.Retained;
        _totalNonRetained += bucket.NonRetained;

        DupFlagCount += bucket.Dup;
        LargePayloadCount += bucket.LargePayloads;
        TopicSmellCount += bucket.TopicSmells;

        var inboundRate = bucket.Messages / elapsed;
        var outboundRate = bucket.OutboundMessages / elapsed;

        var inboundSpike = TrafficRateSpikeDetector.Evaluate(inboundRate, MessagesRateCard.Points);
        var outboundSpike = TrafficRateSpikeDetector.Evaluate(outboundRate, OutboundMessagesRateCard.Points);

        MessagesRateCard.AddSample(inboundRate, now);
        OutboundMessagesRateCard.AddSample(outboundRate, now);
        BandwidthRateCard.AddSample((bucket.Bytes + bucket.OutboundBytes) / elapsed, now);

        MessagesRateCard.SetAlert(
            inboundSpike.IsSpike,
            "SPIKE",
            FormatSpikeTooltip("Inbound", inboundRate, inboundSpike));
        OutboundMessagesRateCard.SetAlert(
            outboundSpike.IsSpike,
            "SPIKE",
            FormatSpikeTooltip("Outbound", outboundRate, outboundSpike));

        _tickNumber++;

        if (bucket.TopicLimitHit)
        {
            IsTopicLimitReached = true;
        }

        if (bucket.TopicStats is not null)
        {
            List<(string Topic, long Messages, long Bytes)>? newCandidates = null;

            foreach (var (topic, stats) in bucket.TopicStats)
            {
                if (_topics.TryGetValue(topic, out var vm))
                {
                    vm.RecordBatch(stats.Messages, stats.Bytes, _tickNumber);
                }
                else
                {
                    newCandidates ??= [];
                    newCandidates.Add((topic, stats.Messages, stats.Bytes));
                }
            }

            if (newCandidates is not null)
            {
                MergeNewTopicCandidates(newCandidates);
            }
        }

        TrafficProfilerTopicViewModel? spikingTopic = null;
        foreach (var topicVm in _topics.Values)
        {
            if (topicVm.CommitBucket(now, elapsed)
                && (spikingTopic is null || topicVm.MessagesPerSecond > spikingTopic.MessagesPerSecond))
            {
                spikingTopic = topicVm;
            }
        }

        var tickHasSpike = inboundSpike.IsSpike || outboundSpike.IsSpike || spikingTopic is not null;
        IsRateSpikeActive = tickHasSpike;
        if (tickHasSpike)
        {
            RateSpikeCount++;
            LastRateSpikeSummary = inboundSpike.IsSpike
                ? FormatSpikeTooltip("Inbound", inboundRate, inboundSpike)
                : outboundSpike.IsSpike
                    ? FormatSpikeTooltip("Outbound", outboundRate, outboundSpike)
                    : $"{spikingTopic!.Topic}: {spikingTopic.RateSpikeTooltip}";
        }

        UniqueTopicsCard.AddSample(_topics.Count, now);

        var payloadSnapshot = _accumulator.GetPayloadSizesSnapshot();
        if (payloadSnapshot.HasData)
        {
            PayloadSizeCard.AddSample(payloadSnapshot.Average, now);
            PayloadDistributionSummary =
                $"Min {SysMetricParser.FormatBytes(payloadSnapshot.Min)} · P95 {SysMetricParser.FormatBytes(payloadSnapshot.P95)} · Max {SysMetricParser.FormatBytes(payloadSnapshot.Max)}";
        }

        UpdateDistributionBars();
        RebuildLeaderboard();
        _detailCoordinator.RefreshOpenDetails();
        TickCompleted?.Invoke(this, EventArgs.Empty);
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        if (!string.IsNullOrEmpty(args.BrokerKey))
        {
            if (_lastBrokerKey is not null
                && !string.Equals(_lastBrokerKey, args.BrokerKey, StringComparison.OrdinalIgnoreCase))
            {
                Reset();
            }

            _lastBrokerKey = args.BrokerKey;
        }

        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        _lastTickTime = DateTimeOffset.UtcNow;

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
        if (!IsPaused)
        {
            _accumulator.Record(eventArgs.ApplicationMessage, IncludeSysTopics);
        }
    }

    void OnMessagePublishedOffThread(MqttApplicationMessage message)
    {
        if (!IsPaused)
        {
            _accumulator.RecordOutbound(message, IncludeSysTopics);
        }
    }

    static string? FormatSpikeTooltip(string direction, double rate, RateSpikeEvaluation evaluation)
    {
        if (!evaluation.IsSpike)
        {
            return null;
        }

        var rateText = rate.ToString("0.0", CultureInfo.InvariantCulture);
        return evaluation.Ratio > 0
            ? $"{direction} rate spike: {rateText} msg/s ({evaluation.Ratio.ToString("0.0", CultureInfo.InvariantCulture)}× baseline avg of {evaluation.BaselineAverage.ToString("0.0", CultureInfo.InvariantCulture)} msg/s)"
            : $"{direction} rate burst: {rateText} msg/s";
    }

    void UpdateDistributionBars()
    {
        DirectionDistributionSegments =
        [
            new SegmentedBarSegment($"Inbound ({SysMetricParser.FormatNumber(TotalInboundMessages)})", TotalInboundMessages, ResourceKey: "ChartSeries1Brush"),
            new SegmentedBarSegment($"Outbound ({SysMetricParser.FormatNumber(TotalOutboundMessages)})", TotalOutboundMessages, ResourceKey: "ChartSeries3Brush")
        ];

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

    void MergeNewTopicCandidates(List<(string Topic, long Messages, long Bytes)> candidates)
    {
        if (_topics.Count + candidates.Count <= MaxTrackedTopics)
        {
            foreach (var (topic, messages, bytes) in candidates)
            {
                var vm = new TrafficProfilerTopicViewModel(topic);
                vm.RecordBatch(messages, bytes, _tickNumber);
                _topics[topic] = vm;
            }

            return;
        }

        IsTopicLimitReached = true;

        candidates.Sort((a, b) =>
        {
            var msgCmp = b.Messages.CompareTo(a.Messages);
            return msgCmp != 0 ? msgCmp : b.Bytes.CompareTo(a.Bytes);
        });

        var candidateIndex = 0;
        while (candidateIndex < candidates.Count && _topics.Count < MaxTrackedTopics)
        {
            var (topic, messages, bytes) = candidates[candidateIndex++];
            var vm = new TrafficProfilerTopicViewModel(topic);
            vm.RecordBatch(messages, bytes, _tickNumber);
            _topics[topic] = vm;
        }

        if (candidateIndex >= candidates.Count)
        {
            return;
        }

        var victims = _topics.Values
            .Where(t => !ReferenceEquals(t, SelectedTopic))
            .OrderBy(t => t.MessageCount)
            .ThenBy(t => t.LastUpdatedTick)
            .ThenBy(t => t.TotalBytes)
            .ToList();

        var victimIndex = 0;
        long evictedInTick = 0;

        for (; candidateIndex < candidates.Count && victimIndex < victims.Count; candidateIndex++)
        {
            var (topic, messages, bytes) = candidates[candidateIndex];
            var victim = victims[victimIndex];

            var shouldEvict = messages > victim.MessageCount
                || (messages == victim.MessageCount && victim.LastUpdatedTick < _tickNumber)
                || (messages == victim.MessageCount && victim.LastUpdatedTick == _tickNumber && bytes > victim.TotalBytes);

            if (!shouldEvict)
            {
                break;
            }

            _topics.Remove(victim.Topic);

            var replacement = new TrafficProfilerTopicViewModel(topic);
            replacement.RecordBatch(messages, bytes, _tickNumber);
            _topics[topic] = replacement;

            evictedInTick++;
            victimIndex++;
        }

        if (evictedInTick > 0)
        {
            EvictedTopicsCount += evictedInTick;
        }
    }

    void RebuildLeaderboard()
    {
        var ranked = _topics.Values
            .OrderByDescending(t => t.MessageCount)
            .ThenByDescending(t => t.TotalBytes)
            .Take(MaxLeaderboardTopics)
            .ToList();

        foreach (var topTopic in ranked)
        {
            topTopic.RefreshSparklinePoints();
        }

        var previousSelection = SelectedTopic;
        TopTopics.SyncOrderInPlace(ranked);

        if (previousSelection is not null && TopTopics.Contains(previousSelection))
        {
            SelectedTopic = previousSelection;
        }
    }
}
