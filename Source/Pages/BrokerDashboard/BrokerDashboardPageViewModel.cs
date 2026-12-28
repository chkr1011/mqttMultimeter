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

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed class BrokerDashboardPageViewModel : BasePageViewModel
{
    readonly IMqttClientService _mqttClientService;
    readonly ILogger<BrokerDashboardPageViewModel> _logger;
    readonly SysBrokerMetricsStore _metricsStore = new();
    readonly SysMetricDetailCoordinator _detailCoordinator = new();
    readonly SourceList<SysRawMetricViewModel> _rawMetricsSource = new();
    readonly Dictionary<string, SysRawMetricViewModel> _rawMetricsByTopic = new(StringComparer.Ordinal);

    CompositeDisposable _streamCleanup = new();
    string? _lastBrokerKey;
    string? _lastClientId;
    bool _wasSysSubscribedBeforeDisconnect;
    string? _sysSubscribedBrokerKey;
    string? _sysSubscribedClientId;

    public BrokerDashboardPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<BrokerDashboardPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _detailCoordinator.ActiveDetailChanged += (_, _) => this.RaisePropertyChanged(nameof(ActiveDetail));
        _detailCoordinator.DetachDetailWindowRequested += detail => DetachDetailWindowRequested?.Invoke(detail);

        TrafficProfiler = new TrafficProfilerViewModel(mqttClientService, logger);
        TrafficProfiler.TickCompleted += (_, _) => _detailCoordinator.RefreshOpenDetails();
        TrafficProfiler.NavigateToTopicExplorerRequested += topic => NavigateToTopicExplorerRequested?.Invoke(topic);
        TrafficProfiler.NavigateToInflightRequested += topic => NavigateToInflightRequested?.Invoke(topic);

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
            .Bind(out var rawMetrics)
            .Subscribe();

        RawMetrics = rawMetrics;

        ToggleSysSubscriptionCommand = ReactiveCommand.CreateFromTask(ToggleSysSubscriptionAsync);
        ClearCommand = ReactiveCommand.Create(Clear);

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
        _mqttClientService.Disconnecting += OnDisconnectingAsync;

        IsConnected = _mqttClientService.IsConnected;
        RebuildVisibleKpiCards();
        UpdateDistributionBars();
    }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ToggleSysSubscriptionCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ClearCommand { get; }

    public TrafficProfilerViewModel TrafficProfiler { get; }

    public SysMetricCardViewModel ClientsConnectedCard => _metricsStore.ClientsConnectedCard;

    public SysMetricCardViewModel SubscriptionsCard => _metricsStore.SubscriptionsCard;

    public SysMetricCardViewModel RetainedMessagesCard => _metricsStore.RetainedMessagesCard;

    public SysMetricCardViewModel HeapMemoryCard => _metricsStore.HeapMemoryCard;

    public SysMetricCardViewModel MessagesReceivedRateCard => _metricsStore.MessagesReceivedRateCard;

    public SysMetricCardViewModel MessagesSentRateCard => _metricsStore.MessagesSentRateCard;

    public SysMetricCardViewModel BytesReceivedRateCard => _metricsStore.BytesReceivedRateCard;

    public SysMetricCardViewModel BytesSentRateCard => _metricsStore.BytesSentRateCard;

    public ObservableCollection<SysMetricCardViewModel> VisibleKpiCards { get; } = [];

    public ReadOnlyObservableCollection<SysRawMetricViewModel> RawMetrics { get; }

    public SysMetricDetailViewModel? ActiveDetail => _detailCoordinator.ActiveDetail;

    public IReadOnlyList<SysMetricDetailViewModel> DetachedDetails => _detailCoordinator.DetachedDetails;

    public event Action<SysMetricDetailViewModel>? DetachDetailWindowRequested;

    public event Action<string>? NavigateToTopicExplorerRequested;

    public event Action<string>? NavigateToInflightRequested;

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

    public string BrokerVersion => _metricsStore.BrokerVersion;

    public string BrokerUptime => _metricsStore.BrokerUptime;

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
            this.RaisePropertyChanged(nameof(IsSysSubscribed));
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
                var result = await _mqttClientService.Subscribe(
                    SysMetricParser.SysTopicFilter,
                    MqttQualityOfServiceLevel.AtMostOnce,
                    cancellationToken).ConfigureAwait(true);

                var firstItem = result?.Items?.FirstOrDefault();
                var isGranted = firstItem is not null
                    && firstItem.ResultCode is MqttClientSubscribeResultCode.GrantedQoS0
                        or MqttClientSubscribeResultCode.GrantedQoS1
                        or MqttClientSubscribeResultCode.GrantedQoS2;

                if (!isGranted)
                {
                    IsSysSubscribed = false;
                    SyncIsolationFlag();
                    this.RaisePropertyChanged(nameof(IsSysSubscribed));

                    var code = firstItem?.ResultCode.ToString() ?? "Unknown";
                    var reason = string.IsNullOrWhiteSpace(result?.ReasonString)
                        ? string.Empty
                        : $" ({result.ReasonString})";
                    StatusMessage = $"Broker refused {SysMetricParser.SysTopicFilter} subscription: {code}{reason}.";
                    return;
                }

                IsSysSubscribed = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to toggle $SYS/# subscription.");
            StatusMessage = ex.Message;
            SyncIsolationFlag();
            this.RaisePropertyChanged(nameof(IsSysSubscribed));
        }
    }

    public void TogglePinTopic(SysRawMetricViewModel rawMetric)
    {
        ArgumentNullException.ThrowIfNull(rawMetric);

        if (_metricsStore.TogglePin(rawMetric))
        {
            RebuildVisibleKpiCards();
        }
    }

    public void UnpinCard(SysMetricCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (_metricsStore.Unpin(card, out var topic))
        {
            if (_rawMetricsByTopic.TryGetValue(topic, out var raw))
            {
                raw.IsPinned = false;
            }

            RebuildVisibleKpiCards();
        }
    }

    public void OpenCardDetail(SysMetricCardViewModel card) => _detailCoordinator.OpenCardDetail(card);

    public void OpenRawMetricDetail(SysRawMetricViewModel rawMetric) => _detailCoordinator.OpenRawMetricDetail(rawMetric);

    public void OpenTrafficTopicDetail(TrafficProfilerTopicViewModel topic) =>
        _detailCoordinator.OpenTrafficTopicDetail(
            topic,
            t => NavigateToTopicExplorerRequested?.Invoke(t),
            t => NavigateToInflightRequested?.Invoke(t));

    public void DetachDetail(SysMetricDetailViewModel detail) => _detailCoordinator.DetachDetail(detail);

    public void RemoveDetachedDetail(SysMetricDetailViewModel detail) => _detailCoordinator.RemoveDetachedDetail(detail);

    public void CloseDetail() => _detailCoordinator.CloseDetail();

    public void Clear()
    {
        _metricsStore.Clear();
        _rawMetricsByTopic.Clear();
        _rawMetricsSource.Clear();

        TotalSysMessagesReceived = 0;
        TrackedTopicsCount = 0;
        StatusMessage = null;
        _detailCoordinator.CloseDetail();

        this.RaisePropertyChanged(nameof(BrokerVersion));
        this.RaisePropertyChanged(nameof(BrokerUptime));
        RebuildVisibleKpiCards();
        UpdateDistributionBars();
        _detailCoordinator.RefreshOpenDetails();
    }

    void RebuildVisibleKpiCards() => _metricsStore.SyncVisibleCards(VisibleKpiCards, HideEmptyCards);

    void UpdateDistributionBars()
    {
        var (messages, bytes, clients) = _metricsStore.BuildDistributionSegments();
        MessageBalanceSegments = messages;
        ByteBalanceSegments = bytes;
        ClientBalanceSegments = clients;
    }

    void SyncIsolationFlag()
    {
        _mqttClientService.IsSysTopicIsolationEnabled = IsSysSubscribed && IsolateSysTopics;
    }

    async Task OnDisconnectingAsync(CancellationToken cancellationToken)
    {
        if (!IsSysSubscribed || !_mqttClientService.IsConnected)
        {
            return;
        }

        try
        {
            await _mqttClientService.Unsubscribe(SysMetricParser.SysTopicFilter, cancellationToken).ConfigureAwait(false);
            await UiThreadDispatcher.InvokeAsync(() =>
            {
                _wasSysSubscribedBeforeDisconnect = false;
                _sysSubscribedBrokerKey = null;
                _sysSubscribedClientId = null;
                IsSysSubscribed = false;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to unsubscribe from $SYS/# before disconnecting.");
        }
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        var isDifferentBroker = !string.IsNullOrEmpty(args.BrokerKey)
            && _lastBrokerKey is not null
            && !string.Equals(_lastBrokerKey, args.BrokerKey, StringComparison.OrdinalIgnoreCase);

        if (isDifferentBroker)
        {
            Clear();
            _wasSysSubscribedBeforeDisconnect = false;
            _sysSubscribedBrokerKey = null;
            _sysSubscribedClientId = null;
        }

        if (!string.IsNullOrEmpty(args.BrokerKey))
        {
            _lastBrokerKey = args.BrokerKey;
        }

        _lastClientId = args.ClientId;

        var shouldRestoreSysSubscription = args.IsSessionPresent
            && _wasSysSubscribedBeforeDisconnect
            && string.Equals(_sysSubscribedBrokerKey, args.BrokerKey, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_sysSubscribedClientId, args.ClientId, StringComparison.Ordinal);

        _wasSysSubscribedBeforeDisconnect = false;
        _sysSubscribedBrokerKey = null;
        _sysSubscribedClientId = null;

        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        IsConnected = true;

        if (shouldRestoreSysSubscription)
        {
            IsSysSubscribed = true;
        }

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
        _wasSysSubscribedBeforeDisconnect = IsSysSubscribed;
        _sysSubscribedBrokerKey = IsSysSubscribed ? _lastBrokerKey : null;
        _sysSubscribedClientId = IsSysSubscribed ? _lastClientId : null;

        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        IsConnected = false;
        IsSysSubscribed = false;
        _mqttClientService.IsSysTopicIsolationEnabled = false;
    }

    void ProcessSysBatch(IList<(string Topic, string Payload, DateTimeOffset Timestamp)> batch)
    {
        var newRawItems = new List<SysRawMetricViewModel>();
        var metadataChanged = false;
        var distributionChanged = false;
        var cardVisibilityMayHaveChanged = false;

        var classifications = new (SysMetricKind Kind, bool IsFallback)[batch.Count];
        for (var i = 0; i < batch.Count; i++)
        {
            var (topic, payload, _) = batch[i];
            var classified = SysMetricParser.ClassifyTopicWithPriority(topic);
            classifications[i] = classified;

            if (!classified.IsFallback
                && classified.Kind != SysMetricKind.Unknown
                && (classified.Kind is SysMetricKind.BrokerVersion or SysMetricKind.BrokerUptime
                    ? !string.IsNullOrWhiteSpace(payload)
                    : SysMetricParser.TryParseNumericPayload(payload, out _)))
            {
                _metricsStore.RegisterPrimaryKind(classified.Kind);
            }
        }

        for (var i = 0; i < batch.Count; i++)
        {
            var (topic, payload, timestamp) = batch[i];
            TotalSysMessagesReceived++;

            if (!_rawMetricsByTopic.TryGetValue(topic, out var rawMetric))
            {
                rawMetric = new SysRawMetricViewModel(topic)
                {
                    IsPinned = _metricsStore.IsPinned(topic)
                };
                _rawMetricsByTopic[topic] = rawMetric;
                newRawItems.Add(rawMetric);
            }

            rawMetric.Update(payload, timestamp);
            _metricsStore.UpdatePinnedSample(topic, payload, timestamp);

            var (kind, isFallback) = classifications[i];
            var (metaChanged, distChanged, cardActivated) = _metricsStore.ApplyMetric(kind, payload, timestamp, isFallback);
            metadataChanged |= metaChanged;
            distributionChanged |= distChanged;
            cardVisibilityMayHaveChanged |= cardActivated;
        }

        if (metadataChanged)
        {
            this.RaisePropertyChanged(nameof(BrokerVersion));
            this.RaisePropertyChanged(nameof(BrokerUptime));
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

        _detailCoordinator.RefreshOpenDetails();
    }

    static Func<SysRawMetricViewModel, bool> BuildFilter(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return static _ => true;
        }

        var trimmed = searchText.Trim();
        return item => item.Topic.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                       || item.CurrentValue.Contains(trimmed, StringComparison.OrdinalIgnoreCase);
    }

    static string DecodePayload(MqttApplicationMessage message)
    {
        return message.Payload.IsEmpty ? string.Empty : Encoding.UTF8.GetString(message.Payload);
    }
}
