using System.Buffers;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Text;
using MQTTnet;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed class PayloadChartMessageViewModel : BaseViewModel
{
    public PayloadChartMessageViewModel(
        DateTime timestamp,
        DateTimeOffset timestampUtc,
        MqttApplicationMessage applicationMessage,
        TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(applicationMessage);

        Timestamp = timestamp;
        TimestampUtc = timestampUtc;
        Topic = applicationMessage.Topic ?? string.Empty;
        PayloadPreview = GeneratePayloadPreview(applicationMessage.Payload);
        PayloadLength = applicationMessage.Payload.Length;
        Retain = applicationMessage.Retain;
        Delay = delay;
        UserPropertyCount = applicationMessage.UserProperties?.Count ?? 0;
        InflightItem = InflightPageItemViewModelFactory.Create(applicationMessage, 0, timestamp);
    }

    public DateTime Timestamp { get; }

    public DateTimeOffset TimestampUtc { get; }

    public string Topic { get; }

    public string PayloadPreview { get; }

    public long PayloadLength { get; }

    public bool Retain { get; }

    public TimeSpan Delay { get; }

    public int UserPropertyCount { get; }

    public bool HasUserProperties => UserPropertyCount > 0;

    public string UserPropertiesBadgeText =>
        UserPropertyCount == 1 ? "1 prop" : $"{UserPropertyCount} props";

    public InflightPageItemViewModel InflightItem { get; }

    static string GeneratePayloadPreview(ReadOnlySequence<byte> payload)
    {
        if (payload.Length == 0)
        {
            return string.Empty;
        }

        const int maxPreviewLength = 100;
        const int maxBytesToDecode = 512;

        var isByteTruncated = payload.Length > maxBytesToDecode;
        var text = Utf8PayloadDecoder.DecodeStrictOrNull(payload, maxBytesToDecode);
        if (text is null)
        {
            return Utf8PayloadDecoder.InvalidUtf8Marker;
        }

        var preview = new StringBuilder(Math.Min(text.Length, maxPreviewLength + 4));
        var truncated = isByteTruncated;

        foreach (var ch in text)
        {
            if (ch == '\r')
            {
                continue;
            }

            if (preview.Length >= maxPreviewLength)
            {
                truncated = true;
                break;
            }

            preview.Append(ch == '\n' ? ' ' : ch);
        }

        if (truncated)
        {
            preview.Append(" ...");
        }

        return preview.ToString();
    }
}
