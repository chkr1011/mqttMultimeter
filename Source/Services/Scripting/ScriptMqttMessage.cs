using System.Buffers;
using System.Text;
using mqttMultimeter.Services.Secrets;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptMqttMessage
{
    internal const string AutoResponderOriginUserProperty = "x-mqttmultimeter-auto-responder";

    public string Topic { get; set; } = string.Empty;

    public byte[] PayloadBytes { get; set; } = [];

    public string Payload => PayloadBytes.Length == 0 ? string.Empty : Encoding.UTF8.GetString(PayloadBytes);

    public string Hex => PayloadBytes.Length == 0 ? string.Empty : Convert.ToHexString(PayloadBytes);

    public string Base64 => PayloadBytes.Length == 0 ? string.Empty : Convert.ToBase64String(PayloadBytes);

    public int Qos { get; set; }

    public bool Retain { get; set; }

    public string? ContentType { get; set; }

    public string? ResponseTopic { get; set; }

    public byte[]? CorrelationData { get; set; }

    public string? CorrelationDataText =>
        CorrelationData is { Length: > 0 } ? Encoding.UTF8.GetString(CorrelationData) : null;

    public uint MessageExpiryInterval { get; set; }

    public int PayloadFormatIndicator { get; set; }

    public Dictionary<string, string> UserProperties { get; set; } = new(StringComparer.Ordinal);

    public string Timestamp { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public static ScriptMqttMessage FromApplicationMessage(MqttApplicationMessage message, DateTimeOffset? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        var payloadBytes = message.Payload.Length > 0 ? message.Payload.ToArray() : [];
        var userProperties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (message.UserProperties is not null)
        {
            foreach (var prop in message.UserProperties)
            {
                if (!string.IsNullOrEmpty(prop.Name) &&
                    !string.Equals(prop.Name, AutoResponderOriginUserProperty, StringComparison.Ordinal))
                {
                    userProperties[prop.Name] = prop.ReadValueAsString() ?? string.Empty;
                }
            }
        }

        return new ScriptMqttMessage
        {
            Topic = message.Topic ?? string.Empty,
            PayloadBytes = payloadBytes,
            Qos = (int)message.QualityOfServiceLevel,
            Retain = message.Retain,
            ContentType = message.ContentType,
            ResponseTopic = message.ResponseTopic,
            CorrelationData = message.CorrelationData?.ToArray(),
            MessageExpiryInterval = message.MessageExpiryInterval,
            PayloadFormatIndicator = (int)message.PayloadFormatIndicator,
            UserProperties = userProperties,
            Timestamp = (timestamp ?? DateTimeOffset.UtcNow).ToString("O")
        };
    }

    public MqttApplicationMessage ToApplicationMessage(bool markAsAutoResponder = false)
    {
        var qosLevel = Enum.IsDefined(typeof(MqttQualityOfServiceLevel), Qos)
            ? (MqttQualityOfServiceLevel)Qos
            : MqttQualityOfServiceLevel.AtMostOnce;

        var formatIndicator = PayloadFormatIndicator == (int)MqttPayloadFormatIndicator.CharacterData
            ? MqttPayloadFormatIndicator.CharacterData
            : MqttPayloadFormatIndicator.Unspecified;

        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(Topic)
            .WithPayload(PayloadBytes)
            .WithQualityOfServiceLevel(qosLevel)
            .WithRetainFlag(Retain)
            .WithMessageExpiryInterval(MessageExpiryInterval)
            .WithPayloadFormatIndicator(formatIndicator);

        if (!string.IsNullOrEmpty(ContentType))
        {
            builder.WithContentType(ContentType);
        }

        if (!string.IsNullOrEmpty(ResponseTopic))
        {
            builder.WithResponseTopic(ResponseTopic);
        }

        if (CorrelationData is { Length: > 0 })
        {
            builder.WithCorrelationData(CorrelationData);
        }

        foreach (var kvp in UserProperties)
        {
            if (!string.IsNullOrEmpty(kvp.Key))
            {
                var resolvedValue = EnvironmentVariableResolver.Resolve(kvp.Value ?? string.Empty);
                builder.WithUserProperty(kvp.Key, Encoding.UTF8.GetBytes(resolvedValue));
            }
        }

        if (markAsAutoResponder)
        {
            builder.WithUserProperty(AutoResponderOriginUserProperty, "1"u8.ToArray());
        }

        return builder.Build();
    }

    public static bool IsAutoResponderMessage(MqttApplicationMessage message)
    {
        if (message.UserProperties is null)
        {
            return false;
        }

        foreach (var prop in message.UserProperties)
        {
            if (string.Equals(prop.Name, AutoResponderOriginUserProperty, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
