using System.Buffers;
using System.Collections.Specialized;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerItemViewModel : BaseViewModel
{
    const int MaxSearchablePayloadBytes = 64 * 1024;

    readonly TopicExplorerPageViewModel _ownerPage;

    public TopicExplorerItemViewModel(TopicExplorerPageViewModel ownerPage, string topic = "")
    {
        _ownerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Topic = topic ?? string.Empty;

        Messages.CollectionChanged += OnMessagesChanged;
    }

    public string Topic { get; }

    public long CurrentPayloadLength
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? CurrentPayloadPreview
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasPayload));
        }
    }

    public bool HasPayload
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasMessages => Messages.Count > 0;

    public bool IsRetained
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public MqttApplicationMessage? LatestApplicationMessage { get; private set; }

    public string? LatestPayloadText { get; private set; }

    public DateTime? LastUpdateTimestamp
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string RelativeAgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public long ReceivedMessageCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public CollectionViewModel<TopicExplorerItemMessageViewModel> Messages { get; } = new();

    public TopicExplorerItemMessageViewModel? SelectedMessage
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long TotalPayloadLength
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FormattedTotalPayloadLength));
        }
    }

    public string FormattedTotalPayloadLength => FormatByteSize(TotalPayloadLength);

    public bool TrackLatestMessage
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);

            // Already jump to the latest message which is currently available.
            SelectedMessage = Messages.Count > 0 ? Messages[^1] : null;
        }
    }

    public void AddMessage(MqttApplicationMessage message, int maxMessagesPerTopic = 0)
    {
        ArgumentNullException.ThrowIfNull(message);

        var timestamp = DateTime.Now;

        ReceivedMessageCount++;
        TotalPayloadLength += message.Payload.Length;
        LastUpdateTimestamp = timestamp;
        RelativeAgeText = RelativeAgeFormatter.Format(timestamp, timestamp);
        LatestApplicationMessage = message;
        LatestPayloadText = ExtractSearchablePayloadText(message.Payload);
        IsRetained = message.Retain && message.Payload.Length > 0;

        var duration = TimeSpan.Zero;
        if (Messages.Count > 0)
        {
            duration = timestamp - Messages[^1].Timestamp;
        }

        var viewModel = new TopicExplorerItemMessageViewModel(timestamp, message, duration);
        viewModel.InflightItem.RepeatMessageRequested += OnInflightItemOnRepeatMessageRequested;
        viewModel.InflightItem.DeleteRetainedMessageRequested += OnInflightItemOnDeleteRetainedMessageRequested;

        Messages.Add(viewModel);

        if (maxMessagesPerTopic > 0 && Messages.Count > maxMessagesPerTopic)
        {
            EnforceHistoryLimit(maxMessagesPerTopic);
        }

        if (TrackLatestMessage)
        {
            SelectedMessage = viewModel;
            return;
        }

        SelectedMessage ??= Messages.Count > 0 ? Messages[0] : null;
    }

    public void EnforceHistoryLimit(int maxMessagesPerTopic)
    {
        if (maxMessagesPerTopic <= 0 || Messages.Count <= maxMessagesPerTopic)
        {
            return;
        }

        var excess = Messages.Count - maxMessagesPerTopic;
        var selectedRemoved = false;

        for (var i = 0; i < excess; i++)
        {
            var oldest = Messages[0];
            if (ReferenceEquals(SelectedMessage, oldest))
            {
                selectedRemoved = true;
            }

            DetachMessage(oldest);
            Messages.RemoveAt(0);
        }

        if (selectedRemoved)
        {
            SelectedMessage = Messages.Count > 0 ? Messages[0] : null;
        }
    }

    public void MarkRetainedCleared()
    {
        IsRetained = false;
    }

    public void RefreshRelativeAge(DateTime now)
    {
        if (LastUpdateTimestamp is null)
        {
            return;
        }

        RelativeAgeText = RelativeAgeFormatter.Format(LastUpdateTimestamp, now);
    }

    public void QuickPublish()
    {
        if (!string.IsNullOrEmpty(Topic))
        {
            _ownerPage.QuickPublish(Topic, LatestPayloadText);
        }
    }

    public void DeleteRetained()
    {
        if (!string.IsNullOrEmpty(Topic))
        {
            var qos = LatestApplicationMessage?.QualityOfServiceLevel ?? MqttQualityOfServiceLevel.AtMostOnce;
            _ownerPage.DeleteRetainedTopic(Topic, qos);
        }
    }

    public void Clear()
    {
        foreach (var message in Messages)
        {
            DetachMessage(message);
        }

        Messages.Clear();
        SelectedMessage = null;
    }

    void DetachMessage(TopicExplorerItemMessageViewModel message)
    {
        message.InflightItem.RepeatMessageRequested -= OnInflightItemOnRepeatMessageRequested;
        message.InflightItem.DeleteRetainedMessageRequested -= OnInflightItemOnDeleteRetainedMessageRequested;
    }

    void OnInflightItemOnDeleteRetainedMessageRequested(object? s, EventArgs _)
    {
        _ownerPage.DeleteRetainedMessage((InflightPageItemViewModel)s!);
    }

    void OnInflightItemOnRepeatMessageRequested(object? s, EventArgs _)
    {
        _ownerPage.RepeatMessage((InflightPageItemViewModel)s!);
    }

    void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var lastMessage = Messages.Count > 0 ? Messages[^1] : null;
        CurrentPayloadPreview = lastMessage?.PayloadPreview ?? string.Empty;
        CurrentPayloadLength = lastMessage?.PayloadLength ?? 0;
        HasPayload = CurrentPayloadLength > 0;
        this.RaisePropertyChanged(nameof(HasMessages));
    }

    static string? ExtractSearchablePayloadText(ReadOnlySequence<byte> payload)
    {
        if (payload.Length == 0)
        {
            return string.Empty;
        }

        try
        {
            var slice = payload.Length > MaxSearchablePayloadBytes
                ? payload.Slice(0, MaxSearchablePayloadBytes)
                : payload;

            return Encoding.UTF8.GetString(slice);
        }
        catch
        {
            return null;
        }
    }

    static string FormatByteSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:0.0} KB";
        }

        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
    }
}
