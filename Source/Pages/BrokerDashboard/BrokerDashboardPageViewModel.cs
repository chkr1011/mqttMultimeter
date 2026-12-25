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
    readonly ReadOnlyObservableCollection<SysRawMetricViewModel> _rawMetrics;

    CompositeDisposable _streamCleanup = new();
    double _clientsConnected;
    double _clientsDisconnected;
    double _messagesReceivedTotal;
    double _messagesSentTotal;
    double _bytesReceivedTotal;
    double _bytesSentTotal;

    public BrokerDashboardPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<BrokerDashboardPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ClientsConnectedCard = new SysMetricCardViewModel(
            "Connected Clients",
            "$SYS/broker/clients/connected",
            mode: SparklineMode.Area);

        SubscriptionsCard = new SysMetricCardViewModel(
            "Subscriptions",
            "$SYS/broker/subscriptions/count",
            mode: SparklineMode.Area);

        RetainedMessagesCard = new SysMetricCardViewModel(
            "Retained Messages",
            "$SYS/broker/retained messages/count",
            mode: SparklineMode.Stepped);

        HeapMemoryCard = new SysMetricCardViewModel(
            "Broker Heap / Memory",
            "$SYS/broker/heap/current",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area);

        MessagesReceivedRateCard = new SysMetricCardViewModel(
            "Messages Received",
            "$SYS/broker/load/messages/received/1min",
            unit: "/min",
            mode: SparklineMode.Area);

        MessagesSentRateCard = new SysMetricCardViewModel(
            "Messages Sent",
            "$SYS/broker/load/messages/sent/1min",
            unit: "/min",
            mode: SparklineMode.Area);

        BytesReceivedRateCard = new SysMetricCardViewModel(
            "Bytes Received",
            "$SYS/broker/load/bytes/received/1min",
            unit: "/min",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area);

        BytesSentRateCard = new SysMetricCardViewModel(
            "Bytes Sent",
            "$SYS/broker/load/bytes/sent/1min",
            unit: "/min",
            valueFormatter: SysMetricParser.FormatBytes,
            mode: SparklineMode.Area);

        var filter = this
            .WhenAnyValue(x => x.FilterText)
            .Throttle(TimeSpan.FromMilliseconds(200))
            .Select(BuildFilter);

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
        UpdateDistributionBars();
    }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ToggleSysSubscriptionCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> ClearCommand { get; }

    public SysMetricCardViewModel ClientsConnectedCard { get; }

    public SysMetricCardViewModel SubscriptionsCard { get; }

    public SysMetricCardViewModel RetainedMessagesCard { get; }

    public SysMetricCardViewModel HeapMemoryCard { get; }

    public SysMetricCardViewModel MessagesReceivedRateCard { get; }

    public SysMetricCardViewModel MessagesSentRateCard { get; }

    public SysMetricCardViewModel BytesReceivedRateCard { get; }

    public SysMetricCardViewModel BytesSentRateCard { get; }

    public ReadOnlyObservableCollection<SysRawMetricViewModel> RawMetrics => _rawMetrics;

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
                // Enable isolation before subscribing so the initial burst of retained $SYS/# messages
                // does not flood Inflight or Topic Explorer.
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

    public void Clear()
    {
        ClientsConnectedCard.Clear();
        SubscriptionsCard.Clear();
        RetainedMessagesCard.Clear();
        HeapMemoryCard.Clear();
        MessagesReceivedRateCard.Clear();
        MessagesSentRateCard.Clear();
        BytesReceivedRateCard.Clear();
        BytesSentRateCard.Clear();

        _rawMetricsByTopic.Clear();
        _rawMetricsSource.Clear();

        BrokerVersion = "—";
        BrokerUptime = "—";
        TotalSysMessagesReceived = 0;
        TrackedTopicsCount = 0;
        StatusMessage = null;

        _clientsConnected = 0;
        _clientsDisconnected = 0;
        _messagesReceivedTotal = 0;
        _messagesSentTotal = 0;
        _bytesReceivedTotal = 0;
        _bytesSentTotal = 0;
        UpdateDistributionBars();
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

        foreach (var (topic, payload, timestamp) in batch)
        {
            TotalSysMessagesReceived++;

            if (!_rawMetricsByTopic.TryGetValue(topic, out var rawMetric))
            {
                rawMetric = new SysRawMetricViewModel(topic);
                _rawMetricsByTopic[topic] = rawMetric;
                newRawItems.Add(rawMetric);
            }

            rawMetric.Update(payload, timestamp);

            var kind = SysMetricParser.ClassifyTopic(topic);
            if (ApplyMetric(kind, payload, timestamp))
            {
                distributionChanged = true;
            }
        }

        if (newRawItems.Count > 0)
        {
            _rawMetricsSource.AddRange(newRawItems);
            TrackedTopicsCount = _rawMetricsByTopic.Count;
        }

        if (distributionChanged)
        {
            UpdateDistributionBars();
        }
    }

    bool ApplyMetric(SysMetricKind kind, string payload, DateTimeOffset timestamp)
    {
        switch (kind)
        {
            case SysMetricKind.BrokerVersion:
                BrokerVersion = string.IsNullOrWhiteSpace(payload) ? "—" : payload.Trim();
                return false;

            case SysMetricKind.BrokerUptime:
                BrokerUptime = SysMetricParser.FormatUptime(payload);
                return false;
        }

        if (!SysMetricParser.TryParseNumericPayload(payload, out var value))
        {
            return false;
        }

        switch (kind)
        {
            case SysMetricKind.ClientsConnected:
                ClientsConnectedCard.AddSample(value, timestamp);
                _clientsConnected = value;
                return true;

            case SysMetricKind.ClientsDisconnected:
                _clientsDisconnected = value;
                return true;

            case SysMetricKind.SubscriptionsCount:
                SubscriptionsCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.RetainedMessagesCount:
                RetainedMessagesCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.HeapCurrent:
                HeapMemoryCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.MessagesReceived1Min:
                MessagesReceivedRateCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.MessagesSent1Min:
                MessagesSentRateCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.BytesReceived1Min:
                BytesReceivedRateCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.BytesSent1Min:
                BytesSentRateCard.AddSample(value, timestamp);
                return false;

            case SysMetricKind.MessagesReceivedTotal:
                _messagesReceivedTotal = value;
                return true;

            case SysMetricKind.MessagesSentTotal:
                _messagesSentTotal = value;
                return true;

            case SysMetricKind.BytesReceivedTotal:
                _bytesReceivedTotal = value;
                return true;

            case SysMetricKind.BytesSentTotal:
                _bytesSentTotal = value;
                return true;

            default:
                return false;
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
