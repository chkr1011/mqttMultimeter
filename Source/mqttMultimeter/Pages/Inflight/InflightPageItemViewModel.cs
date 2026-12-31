using System.Buffers;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Inflight.Filtering;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Text;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.Inflight;

public sealed class InflightPageItemViewModel : BaseViewModel
{
    const int MaxSearchablePayloadBytes = 262_144;

    bool _searchablePayloadDecoded;
    string? _searchablePayloadText;
    (string Name, string Value)[]? _searchableUserProperties;
    string? _correlationKey;
    bool _correlationKeyComputed;

    public InflightPageItemViewModel(MqttApplicationMessage message)
    {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        Payload = message.Payload.Length > 0 ? message.Payload.ToArray() : [];
        Length = Payload.Length;
    }

    public event EventHandler? DeleteRetainedMessageRequested;

    public event EventHandler? DiffMessageRequested;

    public event EventHandler? ExcludeExactTopicRequested;

    public event EventHandler? ExcludeTopicPrefixRequested;

    public event EventHandler? JumpToCorrelatedRequested;

    public event EventHandler? PlotMessageRequested;

    public event EventHandler? RepeatMessageRequested;

    public event EventHandler? TogglePinRequested;

    public string? ContentType => Message.ContentType;

    public string ContentTypeDisplay => string.IsNullOrEmpty(ContentType) ? "—" : ContentType;

    public byte[]? CorrelationData => Message.CorrelationData;

    public string? CorrelationKey
    {
        get
        {
            if (!_correlationKeyComputed)
            {
                _correlationKey = CorrelationData is { Length: > 0 }
                    ? Convert.ToHexString(CorrelationData)
                    : null;
                _correlationKeyComputed = true;
            }

            return _correlationKey;
        }
    }

    public int CorrelatedCount
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasCorrelatedMessages));
            this.RaisePropertyChanged(nameof(CorrelatedCountBadgeText));
        }
    }

    public string CorrelatedCountBadgeText =>
        CorrelatedCount == 1 ? "1 linked" : $"{CorrelatedCount} linked";

    public string CorrelationDataTabHeader =>
        HasCorrelationData ? $"Correlation Data ({CorrelationData!.Length} B)" : "Correlation Data";

    public InflightMessageDirection Direction { get; init; } = InflightMessageDirection.Received;

    public string DirectionLabel => IsPublished ? "Published" : "Received";

    public bool Dup => Message.Dup;

    public string ExcludePrefixMenuHeader => $"Exclude Prefix '{TopicPrefixForExclusion}'";

    public bool HasCorrelatedMessages => CorrelatedCount > 0;

    public bool HasCorrelationData => CorrelationData is { Length: > 0 };

    public bool HasCorrelationMetadata => HasCorrelationData || HasResponseTopic;

    public bool HasResponseTopic => !string.IsNullOrEmpty(ResponseTopic);

    public bool HasSubscriptionColorTag => !string.IsNullOrWhiteSpace(SubscriptionColorTag);

    public bool IsCorrelatedWithSelected
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsPinned
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PinMenuHeader));
            this.RaisePropertyChanged(nameof(PinTooltip));
        }
    }

    public bool IsDiffBaseline
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(DiffBaselineMenuHeader));
        }
    }

    public string DiffBaselineMenuHeader =>
        IsDiffBaseline ? "Clear Diff Baseline" : "Set as Diff Baseline (Left)";

    public bool IsPublished => Direction == InflightMessageDirection.Published;

    public bool IsReceived => Direction == InflightMessageDirection.Received;

    public string JumpToCorrelatedLabel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Jump to Correlated";

    public long Length { get; }

    public MqttApplicationMessage Message { get; }

    public uint MessageExpiryInterval => Message.MessageExpiryInterval;

    public string MessageExpiryIntervalDisplay =>
        MessageExpiryInterval == 0 ? "0 (No expiry)" : $"{MessageExpiryInterval} s";

    public long Number { get; init; }

    public byte[] Payload { get; }

    public MqttPayloadFormatIndicator PayloadFormatIndicator => Message.PayloadFormatIndicator;

    public string PinMenuHeader => IsPinned ? "Unpin Message" : "Pin Message";

    public string PinTooltip => IsPinned ? "Unpin message" : "Pin message for triage";

    public MqttQualityOfServiceLevel QualityOfServiceLevel => Message.QualityOfServiceLevel;

    public string QoSBadgeText => $"QoS {(int)QualityOfServiceLevel}";

    public string ResponseTopic => Message.ResponseTopic;

    public string ResponseTopicDisplay => string.IsNullOrEmpty(ResponseTopic) ? "—" : ResponseTopic;

    public bool Retain => Message.Retain;

    public bool ShowDiffButton { get; set; }

    public bool ShowPlotButton { get; set; }

    public string SizeBadgeText => $"{Length:N0} bytes";

    public IBrush? SubscriptionColorBrush => SubscriptionColorPalette.GetBrush(SubscriptionColorTag);

    public string? SubscriptionColorTag
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSubscriptionColorTag));
            this.RaisePropertyChanged(nameof(SubscriptionColorBrush));
        }
    }

    public string? SubscriptionTagName
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SubscriptionTagTooltip));
        }
    }

    public string? SubscriptionTagTooltip =>
        string.IsNullOrWhiteSpace(SubscriptionTagName)
            ? null
            : $"Matched subscription: {SubscriptionTagName}";

    public List<uint>? SubscriptionIdentifiers => Message.SubscriptionIdentifiers;

    public DateTime Timestamp { get; init; }

    public string Topic => Message.Topic;

    public ushort TopicAlias => Message.TopicAlias;

    public string TopicAliasDisplay =>
        TopicAlias == 0 ? "0 (None)" : TopicAlias.ToString(CultureInfo.InvariantCulture);

    public IReadOnlyList<string> BroaderExclusionPrefixes =>
        field ??= InflightFilterMatcher.BuildBroaderPrefixPatterns(Topic);

    public bool HasBroaderExclusionPrefixes => BroaderExclusionPrefixes.Count > 0;

    public IReadOnlyList<DiscoveredPlottableField> PlottableFields =>
        field ??= PayloadValueExtractor.DiscoverPlottableFields(Payload);

    public bool HasPlottableFields => PlottableFields.Count > 0;

    public bool HasPlottableJsonFields =>
        PlottableFields.Count > 0 && PlottableFields.Any(f => !string.IsNullOrEmpty(f.JsonPath));

    public string TopicPrefixForExclusion => InflightFilterMatcher.BuildPrefixPattern(Topic);

    public UserPropertiesViewModel UserProperties => field ??= CreateReadOnlyUserProperties(Message.UserProperties);

    public string UserPropertiesTabHeader =>
        Message.UserProperties is { Count: > 0 } ? $"User Properties ({Message.UserProperties.Count})" : "User Properties";

    public void ApplySubscriptionTag(SubscriptionTagRule? rule)
    {
        SubscriptionColorTag = rule?.ColorHex;
        SubscriptionTagName = rule is null ? null : $"{rule.SubscriptionName} ({rule.TopicFilter})";
    }

    public string GetSearchablePayloadText()
    {
        if (_searchablePayloadDecoded)
        {
            return _searchablePayloadText ?? string.Empty;
        }

        _searchablePayloadDecoded = true;
        if (Payload.Length == 0)
        {
            _searchablePayloadText = string.Empty;
            return _searchablePayloadText;
        }

        var sliceLength = Math.Min(Payload.Length, MaxSearchablePayloadBytes);
        var strict = Utf8PayloadDecoder.DecodeStrictOrNull(new ReadOnlySequence<byte>(Payload, 0, sliceLength), MaxSearchablePayloadBytes);
        _searchablePayloadText = strict ?? Encoding.UTF8.GetString(Payload, 0, sliceLength);
        return _searchablePayloadText;
    }

    public (string Name, string Value)[] GetSearchableUserProperties()
    {
        if (_searchableUserProperties is not null)
        {
            return _searchableUserProperties;
        }

        var source = Message.UserProperties;
        if (source is null || source.Count == 0)
        {
            _searchableUserProperties = [];
            return _searchableUserProperties;
        }

        var result = new (string Name, string Value)[source.Count];
        for (var i = 0; i < source.Count; i++)
        {
            result[i] = (source[i].Name ?? string.Empty, source[i].ReadValueAsString() ?? string.Empty);
        }

        _searchableUserProperties = result;
        return _searchableUserProperties;
    }

    public void DeleteRetainedMessage()
    {
        DeleteRetainedMessageRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ExcludeExactTopic()
    {
        ExcludeExactTopicRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ExcludeTopicPrefix()
    {
        ExcludeTopicPrefixRequested?.Invoke(this, EventArgs.Empty);
    }

    public void JumpToCorrelated()
    {
        JumpToCorrelatedRequested?.Invoke(this, EventArgs.Empty);
    }

    public void DiffMessage()
    {
        DiffMessageRequested?.Invoke(this, EventArgs.Empty);
    }

    public void PlotMessage()
    {
        PlotMessageRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RepeatMessage()
    {
        RepeatMessageRequested?.Invoke(this, EventArgs.Empty);
    }

    public void TogglePin()
    {
        TogglePinRequested?.Invoke(this, EventArgs.Empty);
    }

    static UserPropertiesViewModel CreateReadOnlyUserProperties(IReadOnlyCollection<MqttUserProperty>? properties)
    {
        var vm = new UserPropertiesViewModel
        {
            IsReadOnly = true
        };
        vm.Load(properties);
        return vm;
    }
}
