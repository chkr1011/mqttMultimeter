using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Sandbox;

internal static class ScriptSandboxSampleBuilder
{
    public static ScriptMqttMessage BuildSampleMessage(
        string? sampleTopic,
        string? samplePayload,
        bool sampleIsHex,
        string? sampleResponseTopic)
    {
        byte[] bytes;
        if (sampleIsHex)
        {
            var raw = samplePayload ?? string.Empty;
            var cleaned = new StringBuilder(raw.Length);
            foreach (var ch in raw)
            {
                if (!char.IsWhiteSpace(ch) && ch != '-' && ch != ':')
                {
                    cleaned.Append(ch);
                }
            }

            bytes = Convert.FromHexString(cleaned.ToString());
        }
        else
        {
            bytes = Encoding.UTF8.GetBytes(samplePayload ?? string.Empty);
        }

        return new ScriptMqttMessage
        {
            Topic = string.IsNullOrWhiteSpace(sampleTopic) ? "test/topic" : sampleTopic.Trim(),
            PayloadBytes = bytes,
            ResponseTopic = string.IsNullOrWhiteSpace(sampleResponseTopic) ? null : sampleResponseTopic.Trim()
        };
    }

    public static string FormatPreProcessorPreview(ScriptMqttMessage message)
    {
        var previewObj = new
        {
            topic = message.Topic,
            qos = message.Qos,
            retain = message.Retain,
            contentType = message.ContentType,
            responseTopic = message.ResponseTopic,
            userProperties = message.UserProperties,
            payload = ParseJsonOrKeepString(message.Payload),
            payloadHex = message.Hex
        };

        return JsonSerializer.Serialize(previewObj, JsClrValueConverter.IndentedJsonOptions);
    }

    public static string FormatAutoResponderReplies(IReadOnlyList<ScriptPublishRequest> replies)
    {
        var formattedReplies = replies.Select(r => new
        {
            topic = r.Topic,
            qos = r.Qos,
            retain = r.Retain,
            contentType = r.ContentType,
            correlationData = r.CorrelationData is { Length: > 0 } ? Encoding.UTF8.GetString(r.CorrelationData) : null,
            userProperties = r.UserProperties,
            payload = ParseJsonOrKeepString(Encoding.UTF8.GetString(r.PayloadBytes))
        });

        return JsonSerializer.Serialize(formattedReplies, JsClrValueConverter.IndentedJsonOptions);
    }

    public static object ParseJsonOrKeepString(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var trimmed = text.AsSpan().Trim();
            if ((trimmed[0] == '{' && trimmed[^1] == '}') || (trimmed[0] == '[' && trimmed[^1] == ']'))
            {
                try
                {
                    var node = JsonNode.Parse(text);
                    if (node is not null)
                    {
                        return node;
                    }
                }
                catch
                {
                    // Fall back to plain string.
                }
            }
        }

        return text;
    }
}
