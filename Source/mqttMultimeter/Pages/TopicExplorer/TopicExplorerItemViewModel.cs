using System.Buffers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.PayloadDiff;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Services.Diff;
using mqttMultimeter.Text;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerItemViewModel : BaseViewModel
{
    const int MaxSearchablePayloadBytes = 64 * 1024;

    readonly TopicExplorerPageViewModel _ownerPage;
    PayloadDiffViewModel? _payloadDiff;
    string? _cachedLatestPayloadText;
    bool _isLatestPayloadDecoded;
    bool _swapDiffDirection;
    bool _isClearing;

    public TopicExplorerItemViewModel(TopicExplorerPageViewModel ownerPage, string topic = "")
    {
        _ownerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Topic = topic ?? string.Empty;

        Messages.CollectionChanged += OnMessagesChanged;
    }

    public PayloadDiffViewModel PayloadDiff => _payloadDiff ??= CreatePayloadDiff();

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

    public string? LatestPayloadText
    {
        get
        {
            if (!_isLatestPayloadDecoded)
            {
                _cachedLatestPayloadText = LatestApplicationMessage is { } message
                    ? Utf8PayloadDecoder.DecodeStrictOrNull(message.Payload, MaxSearchablePayloadBytes)
                    : null;
                _isLatestPayloadDecoded = true;
            }

            return _cachedLatestPayloadText;
        }
    }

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
        set
        {
            if (value is null && !_isClearing && Messages.Count > 0)
            {
                value = Messages[0];
            }

            if (ReferenceEquals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _swapDiffDirection = false;
            UpdateDiffComparison();
        }
    }

    public void EnsureFirstMessageSelected()
    {
        if (SelectedMessage is null && Messages.Count > 0)
        {
            SelectedMessage = Messages[0];
        }
    }

    public TopicExplorerItemMessageViewModel? PinnedBaselineMessage
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            if (field is not null)
            {
                field.IsDiffBaseline = false;
            }

            this.RaiseAndSetIfChanged(ref field, value);

            if (field is not null)
            {
                field.IsDiffBaseline = true;
            }

            this.RaisePropertyChanged(nameof(HasPinnedDiffBaseline));
            this.RaisePropertyChanged(nameof(CanOpenDiff));
            UpdateDiffComparison();
        }
    }

    public bool HasPinnedDiffBaseline => PinnedBaselineMessage is not null;

    public bool CanOpenDiff => Messages.Count >= 2 || HasPinnedDiffBaseline;

    public bool IsDiffModeActive
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            UpdateDiffComparison();
        }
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

    public string FormattedTotalPayloadLength => ByteSizeFormatter.FormatCompactBytes(TotalPayloadLength);

    public bool TrackLatestMessage
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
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
        _isLatestPayloadDecoded = false;
        _cachedLatestPayloadText = null;
        IsRetained = message.Retain && message.Payload.Length > 0;

        var duration = Messages.Count > 0
            ? timestamp - Messages[^1].Timestamp
            : TimeSpan.Zero;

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

        if (SelectedMessage is null && Messages.Count > 0)
        {
            SelectedMessage = Messages[0];
        }
        else if (IsDiffModeActive)
        {
            UpdateDiffComparison();
        }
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
        if (LastUpdateTimestamp is not null)
        {
            RelativeAgeText = RelativeAgeFormatter.Format(LastUpdateTimestamp, now);
        }
    }

    public void QuickPublish()
    {
        if (!string.IsNullOrEmpty(Topic))
        {
            _ownerPage.QuickPublish(Topic, LatestPayloadText);
        }
    }

    /// <summary>
    /// Plots immediately in 1 click when the payload is a scalar number/boolean/state;
    /// otherwise opens the 2-tab Plot Payload overlay dialog for detected properties and custom Json.NET JSONPath.
    /// </summary>
    public void Plot()
    {
        if (string.IsNullOrWhiteSpace(Topic))
        {
            return;
        }

        var sampleBytes = GetCurrentSamplePayloadBytes();
        var discovered = PayloadValueExtractor.DiscoverPlottableFields(sampleBytes);
        var seedHistory = Messages
            .Select(m => (m.Timestamp, m.InflightItem.Payload))
            .ToList();

        if (discovered.Count == 1 && string.IsNullOrEmpty(discovered[0].JsonPath))
        {
            _ownerPage.RequestPlot(new PlotPayloadRequest(
                Topic,
                null,
                seedHistory,
                discovered[0].Kind,
                ChartYAxis.Left,
                ActivatePage: true));
            return;
        }

        _ownerPage.OpenPlotDialog(Topic, sampleBytes, seedHistory);
    }

    byte[] GetCurrentSamplePayloadBytes() =>
        SelectedMessage?.InflightItem.Payload
        ?? (LatestApplicationMessage is { } msg && msg.Payload.Length > 0 ? msg.Payload.ToArray() : []);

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
        _isClearing = true;
        try
        {
            PinnedBaselineMessage = null;
            IsDiffModeActive = false;

            foreach (var message in Messages)
            {
                DetachMessage(message);
            }

            Messages.Clear();
            SelectedMessage = null;
            _payloadDiff?.SetInputs(null, null, isBaselinePinned: false);
        }
        finally
        {
            _isClearing = false;
        }
    }

    PayloadDiffViewModel CreatePayloadDiff()
    {
        var diff = new PayloadDiffViewModel();
        diff.UnpinBaselineRequested += UnpinDiffBaseline;
        diff.SwapRequested += SwapDiffSides;
        return diff;
    }

    public void TogglePinDiffBaseline(TopicExplorerItemMessageViewModel? message)
    {
        if (message is null)
        {
            return;
        }

        if (ReferenceEquals(PinnedBaselineMessage, message))
        {
            UnpinDiffBaseline();
            return;
        }

        _swapDiffDirection = false;
        PinnedBaselineMessage = message;
        IsDiffModeActive = true;
    }

    public void UnpinDiffBaseline()
    {
        _swapDiffDirection = false;
        PinnedBaselineMessage = null;
    }

    public void CompareWithPrevious(TopicExplorerItemMessageViewModel? message)
    {
        if (message is null)
        {
            return;
        }

        _swapDiffDirection = false;
        PinnedBaselineMessage = null;
        SelectedMessage = message;
        IsDiffModeActive = true;
        UpdateDiffComparison();
    }

    public void CompareWithBaseline(TopicExplorerItemMessageViewModel? message)
    {
        if (message is null || PinnedBaselineMessage is null)
        {
            return;
        }

        _swapDiffDirection = false;
        SelectedMessage = message;
        IsDiffModeActive = true;
        UpdateDiffComparison();
    }

    public void SwapDiffSides()
    {
        _swapDiffDirection = !_swapDiffDirection;
        UpdateDiffComparison();
    }

    void UpdateDiffComparison()
    {
        if (!IsDiffModeActive)
        {
            return;
        }

        TopicExplorerItemMessageViewModel? leftMsg;
        TopicExplorerItemMessageViewModel? rightMsg;
        var isPinned = PinnedBaselineMessage is not null;

        if (isPinned)
        {
            leftMsg = PinnedBaselineMessage;
            rightMsg = SelectedMessage ?? (Messages.Count > 0 ? Messages[^1] : null);
        }
        else
        {
            rightMsg = SelectedMessage;
            leftMsg = null;

            if (rightMsg is not null)
            {
                var idx = Messages.IndexOf(rightMsg);
                if (idx > 0)
                {
                    leftMsg = Messages[idx - 1];
                }
            }
        }

        if (leftMsg is null || rightMsg is null)
        {
            PayloadDiff.EmptyStateTitle = Messages.Count < 2
                ? "Waiting for a second message"
                : "Selected message has no predecessor";
            PayloadDiff.EmptyStateDescription = Messages.Count < 2
                ? "At least two messages are needed to compare payloads, or pin a baseline message and wait for updates."
                : "Select a newer message to compare against its immediate predecessor, or right-click any row to pin it as Baseline (Left).";
            PayloadDiff.SetInputs(null, null, isPinned);
            return;
        }

        var leftLabel = isPinned
            ? $"Pinned #{FormatMessagePosition(leftMsg)}"
            : $"Previous #{FormatMessagePosition(leftMsg)}";
        var rightLabel = $"Selected #{FormatMessagePosition(rightMsg)}";

        var leftInput = CreateDiffInput(leftMsg, leftLabel);
        var rightInput = CreateDiffInput(rightMsg, rightLabel);

        if (_swapDiffDirection)
        {
            PayloadDiff.SetInputs(rightInput, leftInput, isPinned);
        }
        else
        {
            PayloadDiff.SetInputs(leftInput, rightInput, isPinned);
        }
    }

    string FormatMessagePosition(TopicExplorerItemMessageViewModel message)
    {
        var idx = Messages.IndexOf(message);
        return idx >= 0 ? (idx + 1).ToString() : "pinned";
    }

    PayloadDiffInput CreateDiffInput(TopicExplorerItemMessageViewModel message, string label) =>
        new(
            Topic: Topic,
            Timestamp: message.Timestamp,
            Payload: message.InflightItem.Payload,
            Label: label,
            Message: message.InflightItem.Message,
            Retain: message.Retain);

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
        this.RaisePropertyChanged(nameof(CanOpenDiff));
    }
}
