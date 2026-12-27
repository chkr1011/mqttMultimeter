using System.Buffers;
using System.Globalization;
using mqttMultimeter.Controls;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Pages.Inflight;

public sealed class InflightPageItemViewModel
{
    public InflightPageItemViewModel(MqttApplicationMessage message)
    {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        Payload = message.Payload.Length > 0 ? message.Payload.ToArray() : [];
        Length = Payload.Length;
    }

    public event EventHandler? DeleteRetainedMessageRequested;

    public event EventHandler? RepeatMessageRequested;

    public string? ContentType => Message.ContentType;

    public string ContentTypeDisplay => string.IsNullOrEmpty(ContentType) ? "—" : ContentType;

    public byte[]? CorrelationData => Message.CorrelationData;

    public bool HasCorrelationData => CorrelationData is { Length: > 0 };

    public string CorrelationDataTabHeader =>
        HasCorrelationData ? $"Correlation Data ({CorrelationData!.Length} B)" : "Correlation Data";

    public bool Dup => Message.Dup;

    public long Length { get; }

    public MqttApplicationMessage Message { get; }

    public uint MessageExpiryInterval => Message.MessageExpiryInterval;

    public string MessageExpiryIntervalDisplay =>
        MessageExpiryInterval == 0 ? "0 (No expiry)" : $"{MessageExpiryInterval} s";

    public long Number { get; init; }

    public byte[] Payload { get; }

    public MqttPayloadFormatIndicator PayloadFormatIndicator => Message.PayloadFormatIndicator;

    public MqttQualityOfServiceLevel QualityOfServiceLevel => Message.QualityOfServiceLevel;

    public string QoSBadgeText => $"QoS {(int)QualityOfServiceLevel}";

    public string ResponseTopic => Message.ResponseTopic;

    public string ResponseTopicDisplay => string.IsNullOrEmpty(ResponseTopic) ? "—" : ResponseTopic;

    public bool Retain => Message.Retain;

    public string SizeBadgeText => $"{Length:N0} bytes";

    public ushort TopicAlias => Message.TopicAlias;

    public string TopicAliasDisplay =>
        TopicAlias == 0 ? "0 (None)" : TopicAlias.ToString(CultureInfo.InvariantCulture);

    public List<uint>? SubscriptionIdentifiers => Message.SubscriptionIdentifiers;

    public DateTime Timestamp { get; init; }

    public string Topic => Message.Topic;

    public UserPropertiesViewModel UserProperties => field ??= CreateReadOnlyUserProperties(Message.UserProperties);

    public string UserPropertiesTabHeader =>
        Message.UserProperties is { Count: > 0 } ? $"User Properties ({Message.UserProperties.Count})" : "User Properties";

    public void DeleteRetainedMessage()
    {
        DeleteRetainedMessageRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RepeatMessage()
    {
        RepeatMessageRequested?.Invoke(this, EventArgs.Empty);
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
