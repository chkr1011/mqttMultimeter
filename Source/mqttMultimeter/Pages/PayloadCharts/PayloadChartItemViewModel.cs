using System.Buffers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.PayloadCharts.State;
using mqttMultimeter.Services.Charting;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed class PayloadChartItemViewModel : BaseViewModel
{
    public const string AllTopicsFilter = "All topics";

    int _nextPaletteIndex;
    bool _isClearingMessages;

    public PayloadChartItemViewModel(PayloadChartsPageViewModel ownerPage, string name = "Untitled Chart")
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Name = string.IsNullOrWhiteSpace(name) ? "Untitled Chart" : name.Trim();
        SelectedTimeWindow = PayloadChartsPageViewModel.TimeWindowOptions[2]; // 5 min default
        Messages.CollectionChanged += OnMessagesCollectionChanged;
    }

    public event Action? ResetZoomRequested;

    public Guid Id { get; init; } = Guid.NewGuid();

    public PayloadChartsPageViewModel OwnerPage { get; }

    public ObservableCollection<PayloadChartSeriesViewModel> Series { get; } = [];

    public ObservableCollection<string> KnownTopics { get; } = [];

    public CollectionViewModel<PayloadChartMessageViewModel> Messages { get; } = new();

    public CollectionViewModel<PayloadChartMessageViewModel> FilteredMessages { get; } = new();

    public ObservableCollection<string> MessageTopicFilterOptions { get; } = [AllTopicsFilter];

    public string SelectedMessageTopicFilter
    {
        get;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? AllTopicsFilter : value;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            RebuildFilteredMessages();
        }
    } = AllTopicsFilter;

    public bool HasMultipleMessageTopics => MessageTopicFilterOptions.Count > 2;

    public PayloadChartMessageViewModel? SelectedMessage
    {
        get;
        set
        {
            if (value is null && !_isClearingMessages && FilteredMessages.Count > 0)
            {
                value = FilteredMessages[0];
            }

            if (ReferenceEquals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SelectedMessageTimestamp));
        }
    }

    public DateTimeOffset? SelectedMessageTimestamp => SelectedMessage?.TimestampUtc;

    public bool TrackLatestMessage
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            if (value && FilteredMessages.Count > 0)
            {
                SelectedMessage = FilteredMessages[^1];
            }
        }
    } = true;

    public bool ShowMessagesPane
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasMessages => Messages.Count > 0;

    public string MessagesCountSummaryText =>
        Messages.Count == 1 ? "1 message" : $"{Messages.Count:N0} messages";

    public IReadOnlyList<MultiSeriesChartSeriesData> RenderSeries
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = "Untitled Chart";

    public string? ConnectionName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Subtitle => Series.Count switch
    {
        0 => "Empty chart",
        1 => "1 series",
        _ => $"{Series.Count} series"
    };

    public bool IsLiveRecording => OwnerPage.IsConnected && !IsPaused;

    public bool IsLivePaused => OwnerPage.IsConnected && IsPaused;

    public bool IsDisconnected => !OwnerPage.IsConnected;

    public void NotifyConnectionStateChanged()
    {
        this.RaisePropertyChanged(nameof(IsLiveRecording));
        this.RaisePropertyChanged(nameof(IsLivePaused));
        this.RaisePropertyChanged(nameof(IsDisconnected));
    }

    public bool HasSeries => Series.Count > 0;

    public bool IsPaused
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            FrozenUntil = value ? DateTimeOffset.UtcNow : null;
            this.RaisePropertyChanged(nameof(PauseButtonLabel));
            this.RaisePropertyChanged(nameof(IsLiveRecording));
            this.RaisePropertyChanged(nameof(IsLivePaused));

            if (!value)
            {
                RefreshRenderSnapshot();
            }
        }
    }

    public string PauseButtonLabel => IsPaused ? "Resume" : "Pause";

    public DateTimeOffset? FrozenUntil
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public TimeWindowOption SelectedTimeWindow
    {
        get;
        set
        {
            if (value is null || Equals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(RollingWindow));
        }
    }

    public TimeSpan? RollingWindow => SelectedTimeWindow.Window;

    public int MaxSamplesPerSeries
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 50, 50_000);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            foreach (var s in Series)
            {
                s.ResizeBuffer(clamped);
            }

            EnforceMessageHistoryLimit(clamped);
            RefreshRenderSnapshot();
        }
    } = 2_000;

    public bool UseNormalizedScaling
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ChartInterpolationMode DefaultInterpolation
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            foreach (var s in Series)
            {
                if (!s.IsDiscreteState)
                {
                    s.Interpolation = value;
                }
            }

            RefreshRenderSnapshot();
        }
    } = ChartInterpolationMode.Linear;

    public bool IsChartZoomed
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string NewSeriesTopic
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(CanAddManualSeries));
        }
    } = string.Empty;

    public string NewSeriesJsonPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public string NewSeriesLabel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public bool NewSeriesUseRightAxis
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanAddManualSeries => !string.IsNullOrWhiteSpace(NewSeriesTopic);

    public string SeriesCountSummaryText =>
        Series.Count == 1 ? "1 series" : $"{Series.Count} series";

    public void TogglePause() => IsPaused = !IsPaused;

    public void RequestResetZoom() => ResetZoomRequested?.Invoke();

    public void DuplicateChart() => OwnerPage.DuplicateItem(this);

    public void ClearAllData()
    {
        foreach (var s in Series)
        {
            s.Clear();
        }

        ClearMessages();
        RefreshRenderSnapshot();
    }

    public void ClearMessages()
    {
        _isClearingMessages = true;
        try
        {
            foreach (var message in Messages)
            {
                DetachMessage(message);
            }

            Messages.Clear();
            FilteredMessages.Clear();
            SelectedMessage = null;
            RebuildMessageTopicFilterOptions();
        }
        finally
        {
            _isClearingMessages = false;
        }
    }

    public void RefreshKnownTopics()
    {
        var topics = OwnerPage.GetKnownTopics();
        KnownTopics.Clear();
        foreach (var topic in topics)
        {
            KnownTopics.Add(topic);
        }
    }

    public void OpenAddSeriesPlotDialog()
    {
        if (!string.IsNullOrWhiteSpace(NewSeriesTopic))
        {
            OwnerPage.OpenPlotDialogForChart(this, NewSeriesTopic);
        }
    }

    public void PrepareSeriesEdit(PayloadChartSeriesViewModel? series)
    {
        if (series is null)
        {
            return;
        }

        var samplePayload = OwnerPage.GetLatestPayloadForTopic(this, series.Topic);
        series.PrepareEdit(samplePayload);
    }

    public void ApplySeriesEdit(PayloadChartSeriesViewModel? series)
    {
        if (series is null)
        {
            return;
        }

        series.ApplyEdit(Messages);
        RefreshRenderSnapshot();
    }

    public void SelectMessageForDataPoint(string seriesId, DateTimeOffset timestampUtc)
    {
        if (Messages.Count == 0)
        {
            return;
        }

        var series = Series.FirstOrDefault(s => string.Equals(s.Id, seriesId, StringComparison.Ordinal));
        var targetTopic = series?.Topic;

        PayloadChartMessageViewModel? best = null;
        var bestTicksDelta = long.MaxValue;

        foreach (var msg in Messages)
        {
            if (targetTopic is not null && !string.Equals(msg.Topic, targetTopic, StringComparison.Ordinal))
            {
                continue;
            }

            var delta = Math.Abs(msg.TimestampUtc.UtcTicks - timestampUtc.UtcTicks);
            if (delta < bestTicksDelta)
            {
                bestTicksDelta = delta;
                best = msg;
            }
        }

        if (best is not null)
        {
            if (!MatchesMessageTopicFilter(best))
            {
                SelectedMessageTopicFilter = AllTopicsFilter;
            }

            TrackLatestMessage = false;
            SelectedMessage = best;
            ShowMessagesPane = true;
        }
    }

    public void RemoveAllSeries()
    {
        foreach (var s in Series)
        {
            s.VisualConfigChanged -= OnSeriesVisualConfigChanged;
        }

        Series.Clear();
        ClearMessages();
        NotifySeriesCollectionChanged();
        RefreshRenderSnapshot();
    }

    public PayloadChartSeriesViewModel AddManualSeries()
    {
        if (string.IsNullOrWhiteSpace(NewSeriesTopic))
        {
            throw new InvalidOperationException("Topic is required.");
        }

        var series = AddOrGetSeries(
            NewSeriesTopic,
            NewSeriesJsonPath,
            NewSeriesLabel,
            NewSeriesUseRightAxis ? ChartYAxis.Right : ChartYAxis.Left,
            DefaultInterpolation,
            isDiscreteState: false);

        NewSeriesTopic = string.Empty;
        NewSeriesJsonPath = string.Empty;
        NewSeriesLabel = string.Empty;
        NewSeriesUseRightAxis = false;

        return series;
    }

    public PayloadChartSeriesViewModel PlotTopic(
        string topic,
        string? jsonPath = null,
        IReadOnlyList<(DateTime Timestamp, byte[] Payload)>? seedHistory = null,
        PlottableFieldKind? hintKind = null,
        ChartYAxis axis = ChartYAxis.Left,
        string? customLabel = null,
        IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? seedMessages = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        var isDiscrete = hintKind is PlottableFieldKind.Boolean or PlottableFieldKind.DiscreteState;
        var interpolation = isDiscrete ? ChartInterpolationMode.Stepped : DefaultInterpolation;

        var series = AddOrGetSeries(topic, jsonPath, customLabel, axis, interpolation, isDiscrete);

        if (seedMessages is { Count: > 0 })
        {
            if (series.SampleCount == 0)
            {
                var minTicks = long.MaxValue;
                var maxTicks = long.MinValue;
                foreach (var (ts, msg) in seedMessages)
                {
                    var dto = ToUtcOffset(ts);
                    var bytes = msg.Payload.Length > 0 ? msg.Payload.ToArray() : [];
                    if (series.TryIngest(bytes, dto))
                    {
                        if (dto.UtcTicks < minTicks) minTicks = dto.UtcTicks;
                        if (dto.UtcTicks > maxTicks) maxTicks = dto.UtcTicks;
                    }
                }

                series.RefreshStatsFromBuffer();
                AutoAdjustWindowForSeededRange(minTicks, maxTicks);
                RefreshRenderSnapshot();
            }

            SeedChartMessages(seedMessages);
        }
        else if (seedHistory is { Count: > 0 })
        {
            if (series.SampleCount == 0)
            {
                var minTicks = long.MaxValue;
                var maxTicks = long.MinValue;
                foreach (var (ts, payload) in seedHistory)
                {
                    var dto = ToUtcOffset(ts);
                    if (series.TryIngest(payload, dto))
                    {
                        if (dto.UtcTicks < minTicks) minTicks = dto.UtcTicks;
                        if (dto.UtcTicks > maxTicks) maxTicks = dto.UtcTicks;
                    }
                }

                series.RefreshStatsFromBuffer();
                AutoAdjustWindowForSeededRange(minTicks, maxTicks);
                RefreshRenderSnapshot();
            }

            var synthesized = seedHistory
                .Select(entry => (entry.Timestamp, new MqttApplicationMessageBuilder()
                    .WithTopic(topic.Trim())
                    .WithPayload(entry.Payload ?? [])
                    .Build()))
                .ToList();
            SeedChartMessages(synthesized);
        }

        return series;
    }

    public PayloadChartSeriesViewModel AddOrGetSeries(
        string topic,
        string? jsonPath,
        string? label,
        ChartYAxis axis,
        ChartInterpolationMode interpolation,
        bool isDiscreteState,
        string? colorHex = null)
    {
        var trimmedTopic = topic.Trim();
        var trimmedPath = string.IsNullOrWhiteSpace(jsonPath) ? null : jsonPath.Trim();

        var existing = Series.FirstOrDefault(s =>
            string.Equals(s.Topic, trimmedTopic, StringComparison.Ordinal) &&
            string.Equals(s.JsonPath ?? string.Empty, trimmedPath ?? string.Empty, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.IsVisible = true;
            RefreshRenderSnapshot();
            return existing;
        }

        var assignedColor = colorHex ?? NextPaletteColor();
        var vm = new PayloadChartSeriesViewModel(
            trimmedTopic,
            trimmedPath,
            label ?? string.Empty,
            assignedColor,
            axis,
            interpolation,
            MaxSamplesPerSeries,
            isDiscreteState);

        vm.VisualConfigChanged += OnSeriesVisualConfigChanged;
        Series.Add(vm);
        NotifySeriesCollectionChanged();
        RefreshRenderSnapshot();
        return vm;
    }

    public void RemoveSeries(PayloadChartSeriesViewModel? series)
    {
        if (series is null)
        {
            return;
        }

        series.VisualConfigChanged -= OnSeriesVisualConfigChanged;
        if (Series.Remove(series))
        {
            NotifySeriesCollectionChanged();
            RefreshRenderSnapshot();
        }
    }

    public string ExportCsv()
    {
        var exportSeries = Series
            .Where(s => s.IsVisible)
            .Select(s => s.BuildCsvSeries())
            .ToList();

        return PayloadChartCsvExporter.ExportToString(exportSeries);
    }

    public void IngestBatch(IList<MqttApplicationMessage> batch, DateTimeOffset now)
    {
        if (Series.Count == 0 || batch.Count == 0)
        {
            return;
        }

        var timestamped = new List<(DateTimeOffset Timestamp, MqttApplicationMessage Message)>(batch.Count);
        foreach (var message in batch)
        {
            timestamped.Add((now, message));
        }

        IngestBatch(timestamped);
    }

    public void IngestBatch(IList<(DateTimeOffset Timestamp, MqttApplicationMessage Message)> batch)
    {
        if (Series.Count == 0 || batch.Count == 0)
        {
            return;
        }

        var anyUpdated = false;

        foreach (var (timestamp, message) in batch)
        {
            if (string.IsNullOrEmpty(message.Topic))
            {
                continue;
            }

            byte[]? payloadBytes = null;
            var matchedTopic = false;
            foreach (var series in Series)
            {
                if (!string.Equals(series.Topic, message.Topic, StringComparison.Ordinal))
                {
                    continue;
                }

                matchedTopic = true;
                payloadBytes ??= message.Payload.Length > 0 ? message.Payload.ToArray() : [];
                if (series.TryIngest(payloadBytes, timestamp))
                {
                    anyUpdated = true;
                }
            }

            if (matchedTopic)
            {
                AppendChartMessage(timestamp.LocalDateTime, timestamp, message);
            }
        }

        if (!anyUpdated)
        {
            return;
        }

        foreach (var s in Series)
        {
            s.RefreshStatsFromBuffer();
        }

        if (!IsPaused)
        {
            RefreshRenderSnapshot();
        }
    }

    public void RefreshRenderSnapshot()
    {
        var visible = new List<MultiSeriesChartSeriesData>(Series.Count);
        foreach (var s in Series)
        {
            if (s.IsVisible)
            {
                visible.Add(s.BuildRenderData());
            }
        }

        RenderSeries = visible;
    }

    public PayloadChartPreset ToPreset() => new()
    {
        Id = Id,
        Name = Name,
        ConnectionName = ConnectionName,
        TimeWindowSeconds = SelectedTimeWindow.Seconds,
        MaxSamplesPerSeries = MaxSamplesPerSeries,
        UseNormalizedScaling = UseNormalizedScaling,
        DefaultInterpolation = DefaultInterpolation,
        Series = Series.Select(s => new PayloadChartSeriesPreset
        {
            Topic = s.Topic,
            JsonPath = s.JsonPath,
            Label = s.Label,
            ColorHex = s.ColorHex,
            Axis = s.Axis,
            Interpolation = s.Interpolation,
            IsVisible = s.IsVisible,
            IsDiscreteState = s.IsDiscreteState
        }).ToList()
    };

    public void ApplyFromPreset(PayloadChartPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        RemoveAllSeries();

        Name = string.IsNullOrWhiteSpace(preset.Name) ? "Untitled Chart" : preset.Name.Trim();
        ConnectionName = preset.ConnectionName;
        SelectedTimeWindow = PayloadChartsPageViewModel.TimeWindowOptions.FirstOrDefault(w => w.Seconds == preset.TimeWindowSeconds)
            ?? PayloadChartsPageViewModel.TimeWindowOptions[2];
        MaxSamplesPerSeries = preset.MaxSamplesPerSeries > 0 ? preset.MaxSamplesPerSeries : 2_000;
        UseNormalizedScaling = preset.UseNormalizedScaling;
        DefaultInterpolation = preset.DefaultInterpolation;

        foreach (var s in preset.Series)
        {
            var added = AddOrGetSeries(
                s.Topic,
                s.JsonPath,
                s.Label,
                s.Axis,
                s.Interpolation,
                s.IsDiscreteState,
                s.ColorHex);
            added.IsVisible = s.IsVisible;
        }

        RefreshRenderSnapshot();
    }

    void OnSeriesVisualConfigChanged() => RefreshRenderSnapshot();

    void OnMessagesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        this.RaisePropertyChanged(nameof(HasMessages));
        this.RaisePropertyChanged(nameof(MessagesCountSummaryText));
    }

    void SeedChartMessages(IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)> seedMessages)
    {
        if (seedMessages.Count == 0)
        {
            return;
        }

        var existingKeys = new HashSet<(string Topic, long UtcTicks)>(
            Messages.Select(m => (m.Topic, m.TimestampUtc.UtcTicks)));

        foreach (var (ts, msg) in seedMessages)
        {
            var dto = ToUtcOffset(ts);
            var topic = msg.Topic ?? string.Empty;
            if (!existingKeys.Add((topic, dto.UtcTicks)))
            {
                continue;
            }

            var displayTs = ts.Kind == DateTimeKind.Utc ? ts.ToLocalTime() : ts;
            AppendChartMessage(displayTs, dto, msg);
        }
    }

    void AppendChartMessage(DateTime displayTimestamp, DateTimeOffset timestampUtc, MqttApplicationMessage message)
    {
        var delay = Messages.Count > 0
            ? displayTimestamp - Messages[^1].Timestamp
            : TimeSpan.Zero;
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        var vm = new PayloadChartMessageViewModel(displayTimestamp, timestampUtc, message, delay);
        vm.InflightItem.RepeatMessageRequested += OnInflightItemRepeatMessageRequested;
        vm.InflightItem.DeleteRetainedMessageRequested += OnInflightItemDeleteRetainedMessageRequested;

        Messages.Add(vm);
        EnsureTopicInFilterOptions(vm.Topic);

        var visibleInFilter = MatchesMessageTopicFilter(vm);
        if (visibleInFilter)
        {
            FilteredMessages.Add(vm);
        }

        EnforceMessageHistoryLimit(MaxSamplesPerSeries);

        if (TrackLatestMessage && visibleInFilter)
        {
            SelectedMessage = vm;
        }
        else if (SelectedMessage is null && FilteredMessages.Count > 0)
        {
            SelectedMessage = FilteredMessages[0];
        }
    }

    void EnforceMessageHistoryLimit(int maxMessages)
    {
        if (maxMessages <= 0 || Messages.Count <= maxMessages)
        {
            return;
        }

        var excess = Messages.Count - maxMessages;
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
            FilteredMessages.Remove(oldest);
        }

        if (selectedRemoved)
        {
            SelectedMessage = FilteredMessages.Count > 0 ? FilteredMessages[0] : null;
        }
    }

    bool MatchesMessageTopicFilter(PayloadChartMessageViewModel message) =>
        string.Equals(SelectedMessageTopicFilter, AllTopicsFilter, StringComparison.Ordinal) ||
        string.Equals(message.Topic, SelectedMessageTopicFilter, StringComparison.Ordinal);

    void EnsureTopicInFilterOptions(string topic)
    {
        if (string.IsNullOrEmpty(topic) || MessageTopicFilterOptions.Contains(topic))
        {
            return;
        }

        MessageTopicFilterOptions.Add(topic);
        this.RaisePropertyChanged(nameof(HasMultipleMessageTopics));
    }

    void RebuildMessageTopicFilterOptions()
    {
        var previousFilter = SelectedMessageTopicFilter;
        MessageTopicFilterOptions.Clear();
        MessageTopicFilterOptions.Add(AllTopicsFilter);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in Series)
        {
            if (!string.IsNullOrEmpty(s.Topic) && seen.Add(s.Topic))
            {
                MessageTopicFilterOptions.Add(s.Topic);
            }
        }

        foreach (var m in Messages)
        {
            if (!string.IsNullOrEmpty(m.Topic) && seen.Add(m.Topic))
            {
                MessageTopicFilterOptions.Add(m.Topic);
            }
        }

        this.RaisePropertyChanged(nameof(HasMultipleMessageTopics));

        if (!MessageTopicFilterOptions.Contains(previousFilter))
        {
            SelectedMessageTopicFilter = AllTopicsFilter;
        }
    }

    void RebuildFilteredMessages()
    {
        _isClearingMessages = true;
        try
        {
            FilteredMessages.Clear();
            foreach (var msg in Messages)
            {
                if (MatchesMessageTopicFilter(msg))
                {
                    FilteredMessages.Add(msg);
                }
            }

            if (SelectedMessage is null || !FilteredMessages.Contains(SelectedMessage))
            {
                SelectedMessage = FilteredMessages.Count > 0
                    ? (TrackLatestMessage ? FilteredMessages[^1] : FilteredMessages[0])
                    : null;
            }
        }
        finally
        {
            _isClearingMessages = false;
        }
    }

    void AutoAdjustWindowForSeededRange(long minTicks, long maxTicks)
    {
        if (minTicks > maxTicks || SelectedTimeWindow.Window is not { } window || window <= TimeSpan.Zero)
        {
            return;
        }

        var spanTicks = maxTicks - minTicks;
        var isOlderThanWindow = DateTimeOffset.UtcNow.UtcTicks - maxTicks > window.Ticks;
        if (spanTicks > window.Ticks || isOlderThanWindow)
        {
            SelectedTimeWindow = PayloadChartsPageViewModel.TimeWindowOptions[^1]; // "All"
        }
    }

    void DetachMessage(PayloadChartMessageViewModel message)
    {
        message.InflightItem.RepeatMessageRequested -= OnInflightItemRepeatMessageRequested;
        message.InflightItem.DeleteRetainedMessageRequested -= OnInflightItemDeleteRetainedMessageRequested;
    }

    void OnInflightItemRepeatMessageRequested(object? sender, EventArgs e)
    {
        if (sender is InflightPageItemViewModel item)
        {
            OwnerPage.RequestRepeatMessage(item);
        }
    }

    void OnInflightItemDeleteRetainedMessageRequested(object? sender, EventArgs e)
    {
        if (sender is InflightPageItemViewModel item)
        {
            OwnerPage.DeleteRetainedMessage(item);
        }
    }

    static DateTimeOffset ToUtcOffset(DateTime ts) =>
        ts.Kind == DateTimeKind.Utc
            ? new DateTimeOffset(ts, TimeSpan.Zero)
            : new DateTimeOffset(ts.ToUniversalTime(), TimeSpan.Zero);

    void NotifySeriesCollectionChanged()
    {
        RebuildMessageTopicFilterOptions();
        this.RaisePropertyChanged(nameof(HasSeries));
        this.RaisePropertyChanged(nameof(SeriesCountSummaryText));
        this.RaisePropertyChanged(nameof(Subtitle));
    }

    string NextPaletteColor()
    {
        var color = PayloadChartSeriesViewModel.PaletteHexColors[_nextPaletteIndex % PayloadChartSeriesViewModel.PaletteHexColors.Length];
        _nextPaletteIndex++;
        return color;
    }
}
