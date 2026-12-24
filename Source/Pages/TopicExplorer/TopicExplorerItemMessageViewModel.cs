using System.Buffers;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using MQTTnet;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerItemMessageViewModel : BaseViewModel
{
    public TopicExplorerItemMessageViewModel(DateTime timestamp, MqttApplicationMessage applicationMessage, TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(applicationMessage);

        Timestamp = timestamp;
        PayloadPreview = GeneratePayloadPreview(applicationMessage.Payload);
        PayloadLength = applicationMessage.Payload.Length;
        Retain = applicationMessage.Retain;

        Delay = delay;
        InflightItem = InflightPageItemViewModelFactory.Create(applicationMessage, 0, timestamp);
    }

    public TimeSpan Delay { get; }

    public InflightPageItemViewModel InflightItem { get; init; }

    public long PayloadLength { get; }

    public string PayloadPreview { get; }

    public bool Retain { get; }

    public DateTime Timestamp { get; }

    static string GeneratePayloadPreview(ReadOnlySequence<byte> payload)
    {
        if (payload.Length == 0)
        {
            return string.Empty;
        }

        // TODO: To settings.
        const int maxPreviewLength = 100;
        // Upper bound in UTF-8 bytes for 100 characters (max 4 bytes/char) plus margin for stripped CRs.
        const int maxBytesToDecode = 512;

        try
        {
            var isByteTruncated = payload.Length > maxBytesToDecode;
            var slice = isByteTruncated ? payload.Slice(0, maxBytesToDecode) : payload;
            var text = Encoding.UTF8.GetString(slice);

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
        catch
        {
            return "[mqttMultimeter:INVALID_UTF8]";
        }
    }
}