using System.Buffers;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text;
using DynamicData;
using DynamicData.Binding;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;
using ReactiveUI.Binding;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed class BrokerDashboardPageViewModel : BasePageViewModel
{
    readonly IMqttClientService _mqttClientService;
    readonly ILogger<BrokerDashboardPageViewModel> _logger;
    readonly SourceList<SysRawMetricViewModel> _rawMetricsSource = new();
    readonly Dictionary<string, SysRawMetricViewModel> _rawMetricsByTopic = new(StringComparer.Ordinal);
    readonly Dictionary<string, SysMetricCardViewModel> _pinnedCardsByTopic = new(StringComparer.Ordinal);
    readonly List<SysMetricCardViewModel> _defaultCards;
    readonly List<SysMetricDetailViewModel> _detachedDetails = [];
    readonly ReadOnlyObservableCollection<SysRawMetricViewModel> _rawMetrics;

    CompositeDisposable _streamCleanup = new();
    double _clientsConnected;
    double _clientsDisconnected;
    double _messagesReceivedTotal;
    double _messagesSentTotal;
    double _bytesReceivedTotal;
    double _bytesSentTotal;
    int _nextCustomAccentIndex = 1;

    public BrokerDashboardPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<BrokerDashboardPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ClientsConnectedCard = new SysMetricCardViewModel(
            "Connected Clients",
            "$SYS/broker/clients/connected",
            mode: SparklineMode.Area,
            accentIndex: 1,
            showAverageLine: true);

        SubscriptionsCard = new SysMetricCardViewModel(
            "Subscriptions",
            "$SYS/broker/subscriptions/count",
            mode: SparklineMode.Area,
            accentIndex: 2,
            showAverageLine: true);

        RetainedMessagesCard = new SysMetricCardViewModel(
            "Retained Messages",
            "$SYS/broker/retained messages/count",
            mode: SparklineMode.Stepped,
            accentIndex: 3);

        HeapMemoryCard = new SysMetricCardViewModel(
            "Broker Heap / Memory",
            "$SYS/broker/heap/current",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 4);

        MessagesReceivedRateCard = new SysMetricCardViewModel(
            "Messages Received",
            "$SYS/broker/load/messages/received/1min",
            unit: "/min",
            mode: SparklineMode.Area,
            accentIndex: 1);

        MessagesSentRateCard = new SysMetricCardViewModel(
            "Messages Sent",
            "$SYS/broker/load/messages/sent/1min",
            unit: "/min",
            mode: SparklineMode.Area,
            accentIndex: 2);

        BytesReceivedRateCard = new SysMetricCardViewModel(
            "Bytes Received",
            "$SYS/broker/load/bytes/received/1min",
            unit: "/min",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 5);

        BytesSentRateCard = new SysMetricCardViewModel(
            "Bytes Sent",
            "$SYS/broker/load/bytes/sent/1min",
            unit: "/min",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area,
            accentIndex: 6);

        _defaultCards =
        [
            ClientsConnectedCard,
            SubscriptionsCard,
            RetainedMessagesCard,
            HeapMemoryCard,
            MessagesReceivedRateCard,
            MessagesSentRateCard,
            BytesReceivedRateCard,
            BytesSentRateCard
        ];

        TrafficProfiler = new TrafficProfilerViewModel(mqttClientService, logger);
        TrafficProfiler.TickCompleted += (_, _) => RefreshOpenDetails();

        var filter = this
            .WhenAnyValue(x => x.FilterText)
            .Throttle(TimeSpan.FromMilliseconds(200))
            .Select(BuildFilter)
            .StartWith(BuildFilter(string.Empty));

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                _rawMetricsSource.Connect()
                    .Filter(filter)
                    .Sort(SortExpressionComparer<SysRawMetricViewModel>.Ascending(m => m.Topic)),
                RxSchedulers.MainThreadScheduler)
            .Bind(out _rawMetrics)
            .Subscribe();

        ToggleSysSubscriptionCommand = ReactiveCommand.CreateFromTask(ToggleSysSubscriptionAsync);
        ClearCommand = ReactiveCommand.Create(Clear);

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;

        IsConnected = _mqttClientService.IsConnected;
        RebuildVisibleKpiCards();
        UpdateDistributionBars();
    }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ToggleSysSubscriptionCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ClearCommand { get; }

    public TrafficProfilerViewModel TrafficProfiler { get; }

    public SysMetricCardViewModel ClientsConnectedCard { get; }

    public SysMetricCardViewModel SubscriptionsCard { get; }

    public SysMetricCardViewModel RetainedMessagesCard { get; }

    public SysMetricCardViewModel HeapMemoryCard { get; }

    public SysMetricCardViewModel MessagesReceivedRateCard { get; }

    public SysMetricCardViewModel MessagesSentRateCard { get; }

    public SysMetricCardViewModel BytesReceivedRateCard { get; }

    public SysMetricCardViewModel BytesSentRateCard { get; }

    public ObservableCollection<SysMetricCardViewModel> VisibleKpiCards { get; } = [];

    public ReadOnlyObservableCollection<SysRawMetricViewModel> RawMetrics => _rawMetrics;

    public SysMetricDetailViewModel? ActiveDetail
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<SysMetricDetailViewModel> DetachedDetails => _detachedDetails;

    public event Action<SysMetricDetailViewModel>? DetachDetailWindowRequested;

    public bool IsConnected
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSysSubscribed
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SubscribeButtonText));
            SyncIsolationFlag();
        }
    }

    public bool IsolateSysTopics
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            SyncIsolationFlag();
        }
    } = true;

    public bool HideEmptyCards
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            RebuildVisibleKpiCards();
        }
    } = true;

    public string SubscribeButtonText => IsSysSubscribed ? "Unsubscribe $SYS/#" : "Subscribe $SYS/#";

    public string BrokerVersion
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string BrokerUptime
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public long TotalSysMessagesReceived
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int TrackedTopicsCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? FilterText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? StatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<SegmentedBarSegment> MessageBalanceSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public IReadOnlyList<SegmentedBarSegment> ByteBalanceSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public IReadOnlyList<SegmentedBarSegment> ClientBalanceSegments
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public async Task ToggleSysSubscriptionAsync(CancellationToken cancellationToken = default)
    {
        if (!_mqttClientService.IsConnected)
        {
            StatusMessage = "Connect to an MQTT broker first to subscribe to $SYS/#.";
            return;
        }

        StatusMessage = null;

        try
        {
            if (IsSysSubscribed)
            {
                await _mqttClientService.Unsubscribe(SysMetricParser.SysTopicFilter, cancellationToken).ConfigureAwait(true);
                IsSysSubscribed = false;
            }
            else
            {
                _mqttClientService.IsSysTopicIsolationEnabled = IsolateSysTopics;
                await _mqttClientService.Subscribe(
                    SysMetricParser.SysTopicFilter,
                    MqttQualityOfServiceLevel.AtMostOnce,
                    cancellationToken).ConfigureAwait(true);
                IsSysSubscribed = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to toggle $SYS/# subscription.");
            StatusMessage = ex.Message;
            SyncIsolationFlag();
        }
    }

    public void TogglePinTopic(SysRawMetricViewModel rawMetric)
    {
        ArgumentNullException.ThrowIfNull(rawMetric);

        if (_pinnedCardsByTopic.ContainsKey(rawMetric.Topic))
        {
            _pinnedCardsByTopic.Remove(rawMetric.Topic);
            rawMetric.IsPinned = false;
            RebuildVisibleKpiCards();
            return;
        }

        var isBytesTopic = rawMetric.Topic.Contains("bytes", StringComparison.OrdinalIgnoreCase)
                           || rawMetric.Topic.Contains("heap", StringComparison.OrdinalIgnoreCase)
                           || rawMetric.Topic.Contains("memory", StringComparison.OrdinalIgnoreCase);

        var accent = _nextCustomAccentIndex;
        _nextCustomAccentIndex = (_nextCustomAccentIndex % 6) + 1;

        var card = new SysMetricCardViewModel(
            SysMetricParser.CreateDisplayTitle(rawMetric.Topic),
            rawMetric.Topic,
            valueFormatter: isBytesTopic ? SysMetricParser.FormatBytes : SysMetricParser.FormatNumber,
            mode: SparklineMode.Area,
            accentIndex: accent,
            isPinnedCustom: true);

        card.SeedFromPoints(rawMetric.GetSnapshot().Points);
        _pinnedCardsByTopic[rawMetric.Topic] = card;
        rawMetric.IsPinned = true;
        RebuildVisibleKpiCards();
    }

    public void UnpinCard(SysMetricCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (!card.IsPinnedCustom)
        {
            return;
        }

        if (_pinnedCardsByTopic.Remove(card.Subtitle))
        {
            if (_rawMetricsByTopic.TryGetValue(card.Subtitle, out var raw))
            {
                raw.IsPinned = false;
            }

            RebuildVisibleKpiCards();
        }
    }

    public void OpenCardDetail(SysMetricCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var hasSecondary = card.SecondaryPoints.Count > 0;
        var detail = new SysMetricDetailViewModel(
            card.Title,
            card.Subtitle,
            card.Unit,
            card.Mode,
            card.FormatValue,
            card.GetSnapshot,
            hasSecondary ? card.GetSecondarySnapshot : null,
            hasSecondary ? "5 min avg" : null);

        detail.CloseRequested += (_, _) => CloseDetail();
        detail.DetachRequested += (_, _) => DetachDetail(detail);
        ActiveDetail = detail;
    }

    public void OpenRawMetricDetail(SysRawMetricViewModel rawMetric)
    {
        ArgumentNullException.ThrowIfNull(rawMetric);

        if (!rawMetric.HasNumericHistory)
        {
            return;
        }

        var isBytesTopic = rawMetric.Topic.Contains("bytes", StringComparison.OrdinalIgnoreCase)
                           || rawMetric.Topic.Contains("heap", StringComparison.OrdinalIgnoreCase)
                           || rawMetric.Topic.Contains("memory", StringComparison.OrdinalIgnoreCase);

        var detail = new SysMetricDetailViewModel(
            SysMetricParser.CreateDisplayTitle(rawMetric.Topic),
            rawMetric.Topic,
            null,
            SparklineMode.Area,
            isBytesTopic ? SysMetricParser.FormatBytes : SysMetricParser.FormatNumber,
            rawMetric.GetSnapshot);

        detail.CloseRequested += (_, _) => CloseDetail();
        detail.DetachRequested += (_, _) => DetachDetail(detail);
        ActiveDetail = detail;
    }

    public void OpenTrafficTopicDetail(TrafficProfilerTopicViewModel topic)
    {
        ArgumentNullException.ThrowIfNull(topic);

        var detail = new SysMetricDetailViewModel(
            topic.Topic,
            "Client-observed message rate",
            "msg/s",
            SparklineMode.Area,
            SysMetricParser.FormatNumber,
            topic.GetSnapshot);

        detail.CloseRequested += (_, _) => CloseDetail();
        detail.DetachRequested += (_, _) => DetachDetail(detail);
        ActiveDetail = detail;
    }

    public void DetachDetail(SysMetricDetailViewModel detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        if (ReferenceEquals(ActiveDetail, detail))
        {
            ActiveDetail = null;
        }

        detail.IsDetached = true;
        if (!_detachedDetails.Contains(detail))
        {
            _detachedDetails.Add(detail);
        }

        DetachDetailWindowRequested?.Invoke(detail);
    }

    public void RemoveDetachedDetail(SysMetricDetailViewModel detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        _detachedDetails.Remove(detail);
    }

    public void CloseDetail()
    {
        ActiveDetail = null;
    }

    void RefreshOpenDetails()
    {
        ActiveDetail?.Refresh();
        for (var i = 0; i < _detachedDetails.Count; i++)
        {
            _detachedDetails[i].Refresh();
        }
    }

    public void Clear()
    {
        foreach (var card in _defaultCards)
        {
            card.Clear();
        }

        foreach (var card in _pinnedCardsByTopic.Values)
        {
            card.Clear();
        }

        _rawMetricsByTopic.Clear();
        _rawMetricsSource.Clear();

        BrokerVersion = "—";
        BrokerUptime = "—";
        TotalSysMessagesReceived = 0;
        TrackedTopicsCount = 0;
        StatusMessage = null;
        ActiveDetail = null;

        _clientsConnected = 0;
        _clientsDisconnected = 0;
        _messagesReceivedTotal = 0;
        _messagesSentTotal = 0;
        _bytesReceivedTotal = 0;
        _bytesSentTotal = 0;

        RebuildVisibleKpiCards();
        UpdateDistributionBars();
    }

    void RebuildVisibleKpiCards()
    {
        var anyDefaultHasData = _defaultCards.Any(c => c.HasData);
        var desired = new List<SysMetricCardViewModel>();

        foreach (var card in _defaultCards)
        {
            if (!HideEmptyCards || !anyDefaultHasData || card.HasData)
            {
                desired.Add(card);
            }
        }

        foreach (var customCard in _pinnedCardsByTopic.Values)
        {
            desired.Add(customCard);
        }

        // Only mutate ObservableCollection when membership or order actually changed.
        if (desired.Count == VisibleKpiCards.Count)
        {
            var identical = true;
            for (var i = 0; i < desired.Count; i++)
            {
                if (!ReferenceEquals(desired[i], VisibleKpiCards[i]))
                {
                    identical = false;
                    break;
                }
            }

            if (identical)
            {
                return;
            }
        }

        VisibleKpiCards.Clear();
        foreach (var card in desired)
        {
            VisibleKpiCards.Add(card);
        }
    }

    void SyncIsolationFlag()
    {
        _mqttClientService.IsSysTopicIsolationEnabled = IsSysSubscribed && IsolateSysTopics;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        IsConnected = true;

        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Select(e => e.ApplicationMessage)
                    .Where(m => SysMetricParser.IsSysTopic(m.Topic))
                    .Select(m => (m.Topic, Payload: DecodePayload(m), Timestamp: DateTimeOffset.UtcNow))
                    .Buffer(TimeSpan.FromMilliseconds(Math.Max(args.BufferMs, 200)))
                    .Where(batch => batch.Count > 0),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(
                ProcessSysBatch,
                ex => _logger.LogError(ex, "Error in $SYS telemetry stream."));

        _streamCleanup.Add(subscription);
    }

    void OnMessageStreamDisconnected()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        IsConnected = false;
        IsSysSubscribed = false;
        _mqttClientService.IsSysTopicIsolationEnabled = false;
    }

    void ProcessSysBatch(IList<(string Topic, string Payload, DateTimeOffset Timestamp)> batch)
    {
        var newRawItems = new List<SysRawMetricViewModel>();
        var distributionChanged = false;
        var cardVisibilityMayHaveChanged = false;

        foreach (var (topic, payload, timestamp) in batch)
        {
            TotalSysMessagesReceived++;

            if (!_rawMetricsByTopic.TryGetValue(topic, out var rawMetric))
            {
                rawMetric = new SysRawMetricViewModel(topic)
                {
                    IsPinned = _pinnedCardsByTopic.ContainsKey(topic)
                };
                _rawMetricsByTopic[topic] = rawMetric;
                newRawItems.Add(rawMetric);
            }

            rawMetric.Update(payload, timestamp);

            if (_pinnedCardsByTopic.TryGetValue(topic, out var pinnedCard)
                && SysMetricParser.TryParseNumericPayload(payload, out var customValue))
            {
                pinnedCard.AddSample(customValue, timestamp);
            }

            var kind = SysMetricParser.ClassifyTopic(topic);
            var (distChanged, cardActivated) = ApplyMetric(kind, payload, timestamp);
            distributionChanged |= distChanged;
            cardVisibilityMayHaveChanged |= cardActivated;
        }

        if (newRawItems.Count > 0)
        {
            _rawMetricsSource.AddRange(newRawItems);
            TrackedTopicsCount = _rawMetricsByTopic.Count;
        }

        if (cardVisibilityMayHaveChanged)
        {
            RebuildVisibleKpiCards();
        }

        if (distributionChanged)
        {
            UpdateDistributionBars();
        }

        RefreshOpenDetails();
    }

    (bool DistributionChanged, bool CardActivated) ApplyMetric(SysMetricKind kind, string payload, DateTimeOffset timestamp)
    {
        switch (kind)
        {
            case SysMetricKind.BrokerVersion:
                BrokerVersion = string.IsNullOrWhiteSpace(payload) ? "—" : payload.Trim();
                return (false, false);

            case SysMetricKind.BrokerUptime:
                BrokerUptime = SysMetricParser.FormatUptime(payload);
                return (false, false);
        }

        if (!SysMetricParser.TryParseNumericPayload(payload, out var value))
        {
            return (false, false);
        }

        switch (kind)
        {
            case SysMetricKind.ClientsConnected:
            {
                var wasEmpty = !ClientsConnectedCard.HasData;
                ClientsConnectedCard.AddSample(value, timestamp);
                _clientsConnected = value;
                return (true, wasEmpty);
            }

            case SysMetricKind.ClientsDisconnected:
                _clientsDisconnected = value;
                return (true, false);

            case SysMetricKind.SubscriptionsCount:
            {
                var wasEmpty = !SubscriptionsCard.HasData;
                SubscriptionsCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.RetainedMessagesCount:
            {
                var wasEmpty = !RetainedMessagesCard.HasData;
                RetainedMessagesCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.HeapCurrent:
            {
                var wasEmpty = !HeapMemoryCard.HasData;
                HeapMemoryCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.MessagesReceived1Min:
            {
                var wasEmpty = !MessagesReceivedRateCard.HasData;
                MessagesReceivedRateCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.MessagesReceived5Min:
                MessagesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false);

            case SysMetricKind.MessagesReceived15Min:
                MessagesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false);

            case SysMetricKind.MessagesSent1Min:
            {
                var wasEmpty = !MessagesSentRateCard.HasData;
                MessagesSentRateCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.MessagesSent5Min:
                MessagesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false);

            case SysMetricKind.MessagesSent15Min:
                MessagesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false);

            case SysMetricKind.BytesReceived1Min:
            {
                var wasEmpty = !BytesReceivedRateCard.HasData;
                BytesReceivedRateCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.BytesReceived5Min:
                BytesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false);

            case SysMetricKind.BytesReceived15Min:
                BytesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false);

            case SysMetricKind.BytesSent1Min:
            {
                var wasEmpty = !BytesSentRateCard.HasData;
                BytesSentRateCard.AddSample(value, timestamp);
                return (false, wasEmpty);
            }

            case SysMetricKind.BytesSent5Min:
                BytesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false);

            case SysMetricKind.BytesSent15Min:
                BytesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false);

            case SysMetricKind.MessagesReceivedTotal:
                _messagesReceivedTotal = value;
                return (true, false);

            case SysMetricKind.MessagesSentTotal:
                _messagesSentTotal = value;
                return (true, false);

            case SysMetricKind.BytesReceivedTotal:
                _bytesReceivedTotal = value;
                return (true, false);

            case SysMetricKind.BytesSentTotal:
                _bytesSentTotal = value;
                return (true, false);

            default:
                return (false, false);
        }
    }

    void UpdateDistributionBars()
    {
        MessageBalanceSegments =
        [
            new SegmentedBarSegment($"Received ({SysMetricParser.FormatNumber(_messagesReceivedTotal)})", _messagesReceivedTotal, ResourceKey: "ChartSeries1Brush"),
            new SegmentedBarSegment($"Sent ({SysMetricParser.FormatNumber(_messagesSentTotal)})", _messagesSentTotal, ResourceKey: "ChartSeries2Brush")
        ];

        ByteBalanceSegments =
        [
            new SegmentedBarSegment($"In ({SysMetricParser.FormatBytes(_bytesReceivedTotal)})", _bytesReceivedTotal, ResourceKey: "ChartSeries5Brush"),
            new SegmentedBarSegment($"Out ({SysMetricParser.FormatBytes(_bytesSentTotal)})", _bytesSentTotal, ResourceKey: "ChartSeries4Brush")
        ];

        ClientBalanceSegments =
        [
            new SegmentedBarSegment($"Connected ({SysMetricParser.FormatNumber(_clientsConnected)})", _clientsConnected, ResourceKey: "ChartSeries2Brush"),
            new SegmentedBarSegment($"Disconnected ({SysMetricParser.FormatNumber(_clientsDisconnected)})", _clientsDisconnected, ResourceKey: "ChartSeries3Brush")
        ];
    }

    static Func<SysRawMetricViewModel, bool> BuildFilter(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return _ => true;
        }

        var trimmed = searchText.Trim();
        return item => item.Topic.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                       || item.CurrentValue.Contains(trimmed, StringComparison.OrdinalIgnoreCase);
    }

    static string DecodePayload(MqttApplicationMessage message)
    {
        if (message.Payload.IsEmpty)
        {
            return string.Empty;
        }

        return Encoding.UTF8.GetString(message.Payload.ToArray());
    }
}
