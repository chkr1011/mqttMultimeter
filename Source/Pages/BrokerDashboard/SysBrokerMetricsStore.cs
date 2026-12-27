using System.Collections.ObjectModel;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Extensions;

namespace mqttMultimeter.Pages.BrokerDashboard;

internal sealed class SysBrokerMetricsStore
{
    readonly List<SysMetricCardViewModel> _defaultCards;
    readonly Dictionary<string, SysMetricCardViewModel> _pinnedCardsByTopic = new(StringComparer.Ordinal);
    readonly HashSet<SysMetricKind> _primaryKindsSeen = [];
    readonly HashSet<SysMetricKind> _fallbackOnlyKinds = [];

    double _clientsConnected;
    double _clientsDisconnected;
    double? _clientsTotal;
    bool _hasExplicitClientsDisconnected;
    double _messagesReceivedTotal;
    double _messagesSentTotal;
    double _publishDroppedTotal;
    double _bytesReceivedTotal;
    double _bytesSentTotal;
    int _nextCustomAccentIndex = 1;

    public SysBrokerMetricsStore()
    {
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
    }

    public SysMetricCardViewModel ClientsConnectedCard { get; }

    public SysMetricCardViewModel SubscriptionsCard { get; }

    public SysMetricCardViewModel RetainedMessagesCard { get; }

    public SysMetricCardViewModel HeapMemoryCard { get; }

    public SysMetricCardViewModel MessagesReceivedRateCard { get; }

    public SysMetricCardViewModel MessagesSentRateCard { get; }

    public SysMetricCardViewModel BytesReceivedRateCard { get; }

    public SysMetricCardViewModel BytesSentRateCard { get; }

    public string BrokerVersion { get; private set; } = "—";

    public string BrokerUptime { get; private set; } = "—";

    public bool IsPinned(string topic) => _pinnedCardsByTopic.ContainsKey(topic);

    public bool TogglePin(SysRawMetricViewModel rawMetric)
    {
        if (_pinnedCardsByTopic.Remove(rawMetric.Topic))
        {
            rawMetric.IsPinned = false;
            return true;
        }

        var accent = _nextCustomAccentIndex;
        _nextCustomAccentIndex = (_nextCustomAccentIndex % 6) + 1;

        var card = new SysMetricCardViewModel(
            SysMetricParser.CreateDisplayTitle(rawMetric.Topic),
            rawMetric.Topic,
            valueFormatter: SysMetricParser.GetSuggestedValueFormatter(rawMetric.Topic),
            mode: SparklineMode.Area,
            accentIndex: accent,
            isPinnedCustom: true);

        card.SeedFromPoints(rawMetric.GetSnapshot().Points);
        _pinnedCardsByTopic[rawMetric.Topic] = card;
        rawMetric.IsPinned = true;
        return true;
    }

    public bool Unpin(SysMetricCardViewModel card, out string unpinnedTopic)
    {
        unpinnedTopic = card.Subtitle;
        return card.IsPinnedCustom && _pinnedCardsByTopic.Remove(card.Subtitle);
    }

    public void UpdatePinnedSample(string topic, string payload, DateTimeOffset timestamp)
    {
        if (_pinnedCardsByTopic.TryGetValue(topic, out var pinnedCard) &&
            SysMetricParser.TryParseNumericPayload(payload, out var customValue))
        {
            pinnedCard.AddSample(customValue, timestamp);
        }
    }

    public void SyncVisibleCards(ObservableCollection<SysMetricCardViewModel> target, bool hideEmptyCards)
    {
        var anyDefaultHasData = _defaultCards.Any(c => c.HasData);
        var desired = new List<SysMetricCardViewModel>(_defaultCards.Count + _pinnedCardsByTopic.Count);

        foreach (var card in _defaultCards)
        {
            if (!hideEmptyCards || !anyDefaultHasData || card.HasData)
            {
                desired.Add(card);
            }
        }

        foreach (var customCard in _pinnedCardsByTopic.Values)
        {
            desired.Add(customCard);
        }

        target.SyncOrderInPlace(desired);
    }

    public void RegisterPrimaryKind(SysMetricKind kind)
    {
        if (kind != SysMetricKind.Unknown)
        {
            _primaryKindsSeen.Add(kind);
        }
    }

    public (bool MetadataChanged, bool DistributionChanged, bool CardActivated) ApplyMetric(
        SysMetricKind kind,
        string payload,
        DateTimeOffset timestamp,
        bool isFallback = false)
    {
        if (kind == SysMetricKind.Unknown)
        {
            return (false, false, false);
        }

        if (isFallback && _primaryKindsSeen.Contains(kind))
        {
            return (false, false, false);
        }

        switch (kind)
        {
            case SysMetricKind.BrokerVersion:
                if (!isFallback)
                {
                    _primaryKindsSeen.Add(kind);
                }

                BrokerVersion = string.IsNullOrWhiteSpace(payload) ? "—" : payload.Trim();
                return (true, false, false);

            case SysMetricKind.BrokerUptime:
                if (!isFallback)
                {
                    _primaryKindsSeen.Add(kind);
                }

                BrokerUptime = SysMetricParser.FormatUptime(payload);
                return (true, false, false);
        }

        if (!SysMetricParser.TryParseNumericPayload(payload, out var value))
        {
            return (false, false, false);
        }

        if (isFallback)
        {
            _fallbackOnlyKinds.Add(kind);
        }
        else
        {
            _primaryKindsSeen.Add(kind);
            if (_fallbackOnlyKinds.Remove(kind))
            {
                ClearFallbackSeries(kind);
            }
        }

        switch (kind)
        {
            case SysMetricKind.ClientsConnected:
                _clientsConnected = value;
                SyncDerivedDisconnectedClients();
                return (false, true, AddPrimarySample(ClientsConnectedCard, value, timestamp));

            case SysMetricKind.ClientsDisconnected:
                _hasExplicitClientsDisconnected = true;
                _clientsDisconnected = value;
                return (false, true, false);

            case SysMetricKind.ClientsTotal:
                _clientsTotal = value;
                SyncDerivedDisconnectedClients();
                return (false, true, false);

            case SysMetricKind.SubscriptionsCount:
                return (false, false, AddPrimarySample(SubscriptionsCard, value, timestamp));

            case SysMetricKind.RetainedMessagesCount:
                return (false, false, AddPrimarySample(RetainedMessagesCard, value, timestamp));

            case SysMetricKind.HeapCurrent:
                return (false, false, AddPrimarySample(HeapMemoryCard, value, timestamp));

            case SysMetricKind.MessagesReceived1Min:
                return (false, false, AddPrimarySample(MessagesReceivedRateCard, value, timestamp));

            case SysMetricKind.MessagesReceived5Min:
                MessagesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false, false);

            case SysMetricKind.MessagesReceived15Min:
                MessagesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false, false);

            case SysMetricKind.MessagesSent1Min:
                return (false, false, AddPrimarySample(MessagesSentRateCard, value, timestamp));

            case SysMetricKind.MessagesSent5Min:
                MessagesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false, false);

            case SysMetricKind.MessagesSent15Min:
                MessagesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false, false);

            case SysMetricKind.BytesReceived1Min:
                return (false, false, AddPrimarySample(BytesReceivedRateCard, value, timestamp));

            case SysMetricKind.BytesReceived5Min:
                BytesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false, false);

            case SysMetricKind.BytesReceived15Min:
                BytesReceivedRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false, false);

            case SysMetricKind.BytesSent1Min:
                return (false, false, AddPrimarySample(BytesSentRateCard, value, timestamp));

            case SysMetricKind.BytesSent5Min:
                BytesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: true);
                return (false, false, false);

            case SysMetricKind.BytesSent15Min:
                BytesSentRateCard.AddSecondarySample(value, timestamp, isFiveMin: false);
                return (false, false, false);

            case SysMetricKind.MessagesReceivedTotal:
                _messagesReceivedTotal = value;
                return (false, true, false);

            case SysMetricKind.MessagesSentTotal:
                _messagesSentTotal = value;
                return (false, true, false);

            case SysMetricKind.PublishDroppedTotal:
                _publishDroppedTotal = value;
                return (false, true, false);

            case SysMetricKind.BytesReceivedTotal:
                _bytesReceivedTotal = value;
                return (false, true, false);

            case SysMetricKind.BytesSentTotal:
                _bytesSentTotal = value;
                return (false, true, false);

            default:
                return (false, false, false);
        }
    }

    public (IReadOnlyList<SegmentedBarSegment> Messages, IReadOnlyList<SegmentedBarSegment> Bytes, IReadOnlyList<SegmentedBarSegment> Clients) BuildDistributionSegments()
    {
        IReadOnlyList<SegmentedBarSegment> messages = _publishDroppedTotal > 0
            ?
            [
                new SegmentedBarSegment($"Received ({SysMetricParser.FormatNumber(_messagesReceivedTotal)})", _messagesReceivedTotal, ResourceKey: "ChartSeries1Brush"),
                new SegmentedBarSegment($"Sent ({SysMetricParser.FormatNumber(_messagesSentTotal)})", _messagesSentTotal, ResourceKey: "ChartSeries2Brush"),
                new SegmentedBarSegment($"Dropped ({SysMetricParser.FormatNumber(_publishDroppedTotal)})", _publishDroppedTotal, ResourceKey: "ChartSeries3Brush")
            ]
            :
            [
                new SegmentedBarSegment($"Received ({SysMetricParser.FormatNumber(_messagesReceivedTotal)})", _messagesReceivedTotal, ResourceKey: "ChartSeries1Brush"),
                new SegmentedBarSegment($"Sent ({SysMetricParser.FormatNumber(_messagesSentTotal)})", _messagesSentTotal, ResourceKey: "ChartSeries2Brush")
            ];

        IReadOnlyList<SegmentedBarSegment> bytes =
        [
            new SegmentedBarSegment($"In ({SysMetricParser.FormatBytes(_bytesReceivedTotal)})", _bytesReceivedTotal, ResourceKey: "ChartSeries5Brush"),
            new SegmentedBarSegment($"Out ({SysMetricParser.FormatBytes(_bytesSentTotal)})", _bytesSentTotal, ResourceKey: "ChartSeries4Brush")
        ];

        IReadOnlyList<SegmentedBarSegment> clients =
        [
            new SegmentedBarSegment($"Connected ({SysMetricParser.FormatNumber(_clientsConnected)})", _clientsConnected, ResourceKey: "ChartSeries2Brush"),
            new SegmentedBarSegment($"Disconnected ({SysMetricParser.FormatNumber(_clientsDisconnected)})", _clientsDisconnected, ResourceKey: "ChartSeries3Brush")
        ];

        return (messages, bytes, clients);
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

        BrokerVersion = "—";
        BrokerUptime = "—";
        _clientsConnected = 0;
        _clientsDisconnected = 0;
        _clientsTotal = null;
        _hasExplicitClientsDisconnected = false;
        _messagesReceivedTotal = 0;
        _messagesSentTotal = 0;
        _publishDroppedTotal = 0;
        _bytesReceivedTotal = 0;
        _bytesSentTotal = 0;
        _primaryKindsSeen.Clear();
        _fallbackOnlyKinds.Clear();
    }

    void ClearFallbackSeries(SysMetricKind kind)
    {
        switch (kind)
        {
            case SysMetricKind.ClientsConnected:
                ClientsConnectedCard.ClearPrimarySeries();
                break;
            case SysMetricKind.RetainedMessagesCount:
                RetainedMessagesCard.ClearPrimarySeries();
                break;
            case SysMetricKind.HeapCurrent:
                HeapMemoryCard.ClearPrimarySeries();
                break;
            case SysMetricKind.MessagesReceived1Min:
                MessagesReceivedRateCard.ClearPrimarySeries();
                break;
            case SysMetricKind.MessagesReceived5Min:
                MessagesReceivedRateCard.ClearFiveMinSeries();
                break;
            case SysMetricKind.MessagesSent1Min:
                MessagesSentRateCard.ClearPrimarySeries();
                break;
            case SysMetricKind.MessagesSent5Min:
                MessagesSentRateCard.ClearFiveMinSeries();
                break;
        }
    }

    static bool AddPrimarySample(SysMetricCardViewModel card, double value, DateTimeOffset timestamp)
    {
        var wasEmpty = !card.HasData;
        card.AddSample(value, timestamp);
        return wasEmpty;
    }

    void SyncDerivedDisconnectedClients()
    {
        if (!_hasExplicitClientsDisconnected && _clientsTotal.HasValue)
        {
            _clientsDisconnected = Math.Max(0, _clientsTotal.Value - _clientsConnected);
        }
    }
}
