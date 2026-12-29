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

    public TopicExplorerItemViewModel(TopicExplorerPageViewModel ownerPage, string topic = "")
    {
        _ownerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Topic = topic ?? string.Empty;

        Messages.CollectionChanged += OnMessagesChanged;
    }

    public PayloadDiffViewModel PayloadDiff => _payloadDiff ??= CreatePayloadDiff();

    public ObservableCollection<PlottableFieldChoiceViewModel> PlottableFieldChoices { get; } = [];

    public bool HasPlottableFieldChoices => PlottableFieldChoices.Count > 0;

    public string CustomPlotJsonPath
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            this.RaisePropertyChanged(nameof(CanPlotCustomJsonPath));
            UpdateCustomPlotPathPreview();
        }
    } = string.Empty;

    public bool CustomPlotUseRightAxis
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanPlotCustomJsonPath => !string.IsNullOrWhiteSpace(CustomPlotJsonPath);

    public string CustomPlotPathPreviewText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Enter a Json.NET path (e.g. $.sensors.temp or $.items[0].value)";

    public bool IsCustomPlotPathMatched
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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
            if (ReferenceEquals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _swapDiffDirection = false;
            UpdateDiffComparison();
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
    /// otherwise populates <see cref="PlottableFieldChoices"/> for the JSON field picker flyout.
    /// Returns true if plotted immediately (no flyout needed).
    /// </summary>
    public bool TryQuickPlotOrPrepareFieldPicker()
    {
        if (string.IsNullOrWhiteSpace(Topic))
        {
            return true;
        }

        var sampleBytes = SelectedMessage?.InflightItem.Payload
            ?? (LatestApplicationMessage is { } msg && msg.Payload.Length > 0 ? msg.Payload.ToArray() : []);

        var discovered = PayloadValueExtractor.DiscoverPlottableFields(sampleBytes);
        PlottableFieldChoices.Clear();

        if (discovered.Count == 1 && string.IsNullOrEmpty(discovered[0].JsonPath))
        {
            PlotFields([(null, discovered[0].Kind, ChartYAxis.Left)]);
            this.RaisePropertyChanged(nameof(HasPlottableFieldChoices));
            return true;
        }

        for (var i = 0; i < discovered.Count; i++)
        {
            PlottableFieldChoices.Add(new PlottableFieldChoiceViewModel(discovered[i], isSelected: i == 0));
        }

        UpdateCustomPlotPathPreview();
        this.RaisePropertyChanged(nameof(HasPlottableFieldChoices));
        return false;
    }

    public bool PlotCustomJsonPath()
    {
        if (string.IsNullOrWhiteSpace(Topic) || string.IsNullOrWhiteSpace(CustomPlotJsonPath))
        {
            return false;
        }

        var path = CustomPlotJsonPath.Trim();
        var preview = PayloadValueExtractor.EvaluateJsonPathPreview(GetCurrentSamplePayloadBytes(), path);
        var axis = CustomPlotUseRightAxis ? ChartYAxis.Right : ChartYAxis.Left;

        PlotFields([(path, preview.Kind, axis)]);
        return true;
    }

    void UpdateCustomPlotPathPreview()
    {
        var result = PayloadValueExtractor.EvaluateJsonPathPreview(GetCurrentSamplePayloadBytes(), CustomPlotJsonPath);
        IsCustomPlotPathMatched = result.IsMatched;
        CustomPlotPathPreviewText = result.DisplayText;
    }

    byte[] GetCurrentSamplePayloadBytes() =>
        SelectedMessage?.InflightItem.Payload
        ?? (LatestApplicationMessage is { } msg && msg.Payload.Length > 0 ? msg.Payload.ToArray() : []);

    public bool PlotSelectedFields()
    {
        var selected = PlottableFieldChoices
            .Where(c => c.IsSelected)
            .Select(c => (
                JsonPath: string.IsNullOrEmpty(c.JsonPath) ? null : c.JsonPath,
                Kind: (PlottableFieldKind?)c.Field.Kind,
                Axis: c.UseRightAxis ? ChartYAxis.Right : ChartYAxis.Left))
            .ToList();

        if (selected.Count == 0)
        {
            return false;
        }

        PlotFields(selected);
        return true;
    }

    public void SelectAllPlottableFields()
    {
        foreach (var choice in PlottableFieldChoices)
        {
            choice.IsSelected = true;
        }
    }

    public void PlotRawTopic()
    {
        if (!string.IsNullOrWhiteSpace(Topic))
        {
            PlotFields([(null, null, ChartYAxis.Left)]);
        }
    }

    void PlotFields(IReadOnlyList<(string? JsonPath, PlottableFieldKind? Kind, ChartYAxis Axis)> fields)
    {
        var seedHistory = Messages
            .Select(m => (m.Timestamp, m.InflightItem.Payload))
            .ToList();

        for (var i = 0; i < fields.Count; i++)
        {
            var (jsonPath, kind, axis) = fields[i];
            _ownerPage.RequestPlot(new PlotPayloadRequest(
                Topic,
                jsonPath,
                seedHistory,
                kind,
                axis,
                ActivatePage: i == fields.Count - 1));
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
