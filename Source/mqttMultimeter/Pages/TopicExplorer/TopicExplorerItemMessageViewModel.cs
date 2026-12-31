using System.Buffers;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Text;
using MQTTnet;
using ReactiveUI;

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
            this.RaisePropertyChanged(nameof(PinBaselineMenuHeader));
        }
    }

    public string PinBaselineMenuHeader =>
        IsDiffBaseline ? "Unpin Diff Baseline" : "Pin as Diff Baseline (Left)";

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
