using System.Buffers;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Pages.Inflight.Export.Model;

public sealed class InflightPageExportMessage
{
    public string? ContentType { get; set; }

    public byte[]? CorrelationData { get; set; }

    public InflightMessageDirection Direction { get; set; } = InflightMessageDirection.Received;

    public bool Dup { get; set; }

    public uint MessageExpiryInterval { get; set; }

    public byte[]? Payload { get; set; }

    public MqttPayloadFormatIndicator PayloadFormatIndicator { get; set; } = MqttPayloadFormatIndicator.Unspecified;

    public MqttQualityOfServiceLevel QualityOfServiceLevel { get; set; }

    public string? ResponseTopic { get; set; }

    public bool Retain { get; set; }

    public List<uint>? SubscriptionIdentifiers { get; set; }

    public DateTime? Timestamp { get; set; }

    public string? Topic { get; set; }

    public ushort TopicAlias { get; set; }

    public List<MqttUserProperty>? UserProperties { get; set; }

    public static InflightPageExportMessage FromApplicationMessage(
        MqttApplicationMessage message,
        DateTime? timestamp = null,
        InflightMessageDirection direction = InflightMessageDirection.Received)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new InflightPageExportMessage
        {
            Direction = direction,
            Topic = message.Topic,
            ResponseTopic = message.ResponseTopic,
            QualityOfServiceLevel = message.QualityOfServiceLevel,
            Retain = message.Retain,
            Dup = message.Dup,
            ContentType = message.ContentType,
            CorrelationData = message.CorrelationData,
            SubscriptionIdentifiers = message.SubscriptionIdentifiers,
            TopicAlias = message.TopicAlias,
            MessageExpiryInterval = message.MessageExpiryInterval,
            PayloadFormatIndicator = message.PayloadFormatIndicator,
            UserProperties = message.UserProperties,
            Timestamp = timestamp,
            Payload = message.Payload.Length > 0 ? message.Payload.ToArray() : []
        };
    }

    public MqttApplicationMessage ToApplicationMessage()
    {
        return new MqttApplicationMessage
        {
            Topic = Topic,
            ResponseTopic = ResponseTopic,
            QualityOfServiceLevel = QualityOfServiceLevel,
            Retain = Retain,
            Dup = Dup,
            ContentType = ContentType,
            CorrelationData = CorrelationData,
            SubscriptionIdentifiers = SubscriptionIdentifiers,
            TopicAlias = TopicAlias,
            MessageExpiryInterval = MessageExpiryInterval,
            PayloadFormatIndicator = PayloadFormatIndicator,
            UserProperties = UserProperties,
            PayloadSegment = new ArraySegment<byte>(Payload ?? [])
        };
    }
}
