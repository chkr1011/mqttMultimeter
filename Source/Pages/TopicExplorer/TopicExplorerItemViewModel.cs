using System.Collections.Specialized;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerItemViewModel : BaseViewModel
{
    readonly TopicExplorerPageViewModel _ownerPage;

    public TopicExplorerItemViewModel(TopicExplorerPageViewModel ownerPage)
    {
        _ownerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));

        Messages.CollectionChanged += OnMessagesChanged;
    }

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

    public DateTime? LastUpdateTimestamp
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
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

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

    public void AddMessage(MqttApplicationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);


        var timestamp = DateTime.Now;

        TotalPayloadLength += message.Payload.Length;
        LastUpdateTimestamp = timestamp;

        var duration = TimeSpan.Zero;
        if (Messages.Count > 0)
        {
            duration = timestamp - Messages[^1].Timestamp;
        }

        var viewModel = new TopicExplorerItemMessageViewModel(timestamp, message, duration);
        viewModel.InflightItem.RepeatMessageRequested += OnInflightItemOnRepeatMessageRequested;
        viewModel.InflightItem.DeleteRetainedMessageRequested += OnInflightItemOnDeleteRetainedMessageRequested;

        Messages.Add(viewModel);

        if (TrackLatestMessage)
        {
            SelectedMessage = viewModel;
            return;
        }

        SelectedMessage ??= Messages[0];
    }

    public void Clear()
    {
        foreach (var message in Messages)
        {
            message.InflightItem.RepeatMessageRequested -= OnInflightItemOnRepeatMessageRequested;
            message.InflightItem.DeleteRetainedMessageRequested -= OnInflightItemOnDeleteRetainedMessageRequested;
        }

        Messages.Clear();
        SelectedMessage = null;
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
    }
}