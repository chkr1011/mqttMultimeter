using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Avalonia.Threading;
using DynamicData;
using DynamicData.Binding;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Controls.PayloadDiff;
using mqttMultimeter.Extensions;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Pages.Inflight.Filtering;
using mqttMultimeter.Pages.Inflight.State;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Services.Diff;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.State;
using MQTTnet;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Inflight;

public sealed class InflightPageViewModel : StreamRecordingPageViewModelBase<InflightPageItemViewModel>
{
    readonly InflightPageItemExportService _exportService;
    readonly ILogger<InflightPageViewModel> _logger;
    readonly IMqttClientService _mqttClientService;
    readonly SubscriptionsPageViewModel? _subscriptionsPage;

    readonly Subject<Unit> _debouncedFilterTrigger = new();
    readonly Subject<Unit> _immediateFilterTrigger = new();
    readonly HashSet<string> _excludedTopicSet = new(StringComparer.Ordinal);
    readonly List<InflightPageItemViewModel> _highlightedCorrelatedItems = [];

    InflightPageItemViewModel? _lastSelectedForCorrelation;
    InflightPageItemViewModel? _diffLeftOverride;
    bool _swapDiffDirection;
    IReadOnlyList<SubscriptionTagRule> _subscriptionTagRules = [];
    long _counter;

    public InflightPageViewModel(
        IMqttClientService mqttClientService,
        InflightPageItemExportService exportService,
        ILogger<InflightPageViewModel> logger,
        SubscriptionsPageViewModel? subscriptionsPage = null,
        IStateService? stateService = null)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _subscriptionsPage = subscriptionsPage;

        if (stateService is not null)
        {
            stateService.Saving += SaveState;
            LoadState(stateService);
        }

        if (_subscriptionsPage is not null)
        {
            _subscriptionTagRules = _subscriptionsPage.GetColorTagRules();
            _subscriptionsPage.SubscriptionTagsChanged += OnSubscriptionTagsChanged;
        }

        var filterStream = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                Observable.Merge(
                    _debouncedFilterTrigger.Throttle(TimeSpan.FromMilliseconds(250)),
                    _immediateFilterTrigger),
                RxSchedulers.MainThreadScheduler)
            .Select(_ => BuildFilterPredicate())
            .StartWith(BuildFilterPredicate());

        Items = BindStreamItems(
            source => source
                .Filter(filterStream)
                .Sort(SortExpressionComparer<InflightPageItemViewModel>.Ascending(t => t.Number)),
            nameof(HasItems),
            nameof(ItemCount),
            nameof(ItemCountSummaryText),
            nameof(ShowJumpToLatestButton),
            nameof(JumpToLatestButtonText));

        ((INotifyCollectionChanged)Items).CollectionChanged += OnVisibleItemsCollectionChanged;

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += DisconnectBufferedStream;
        _mqttClientService.MessagePublished += OnMessagePublished;

        PayloadDiff = new PayloadDiffViewModel
        {
            ShowCloseButton = true
        };
        PayloadDiff.CloseRequested += CloseDiffView;
        PayloadDiff.UnpinBaselineRequested += ClearDiffBaseline;
        PayloadDiff.SwapRequested += SwapDiffSides;

        IsRecordingEnabled = true;
    }

    public PayloadDiffViewModel PayloadDiff { get; }

    public event Action<InflightPageItemViewModel>? RepeatMessageRequested;

    public event Action<InflightPageItemViewModel>? ScrollToItemRequested;

    public event Action<PlotPayloadRequest>? PlotPayloadRequested;

    public Func<(IReadOnlyList<PlotTargetChartOption> Charts, Guid? SelectedChartId)>? TargetChartOptionsProvider { get; set; }

    public int ActiveFilterCount => BuildFilterCriteria().CountActiveCriteria();

    public string ActiveFiltersSummaryText =>
        ActiveFilterCount == 1 ? "1 active filter" : $"{ActiveFilterCount} active filters";

    public string CustomTimeFromText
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
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    } = string.Empty;

    public string CustomTimeToText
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
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    } = string.Empty;

    public InflightDirectionFilterMode DirectionFilterMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(DirectionFilterModeIndex));
            if (value == InflightDirectionFilterMode.PublishedOnly && !ShowPublishedMessages)
            {
                ShowPublishedMessages = true;
            }

            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = InflightDirectionFilterMode.All;

    public int DirectionFilterModeIndex
    {
        get => (int)DirectionFilterMode;
        set
        {
            var mode = Enum.IsDefined(typeof(InflightDirectionFilterMode), value)
                ? (InflightDirectionFilterMode)value
                : InflightDirectionFilterMode.All;
            DirectionFilterMode = mode;
        }
    }

    public ObservableCollection<string> ExcludedTopics { get; } = [];

    public string ExcludedTopicsSummaryText =>
        ExcludedTopics.Count == 1
            ? "1 excluded topic/prefix"
            : $"{ExcludedTopics.Count} excluded topics/prefixes";

    public ObservableCollection<InflightFilterPreset> FilterPresets { get; } = [];

    public string? FilterText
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
            this.RaisePropertyChanged(nameof(HasFilterText));
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    }

    public string? FilterValidationError
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasFilterValidationError));
        }
    }

    public bool HasActiveFilters => ActiveFilterCount > 0;

    public bool HasExcludedTopics => ExcludedTopics.Count > 0;

    public bool HasFilterPresets => FilterPresets.Count > 0;

    public bool HasFilterText => !string.IsNullOrEmpty(FilterText);

    public bool HasFilterValidationError => !string.IsNullOrEmpty(FilterValidationError);

    public bool HasItems => Items.Count > 0;

    public bool HasPinnedItems => PinnedCount > 0;

    public bool IncludeQos0
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = true;

    public bool IncludeQos1
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = true;

    public bool IncludeQos2
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = true;

    public bool IsAdvancedFiltersExpanded
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsAutoScrollEnabled
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            if (value)
            {
                UnseenNewItemsCount = 0;
            }

            this.RaisePropertyChanged(nameof(ShowJumpToLatestButton));
            this.RaisePropertyChanged(nameof(JumpToLatestButtonText));
        }
    } = true;

    public bool IsCustomTimeRange => TimeRangeMode == InflightTimeRangeMode.Custom;

    public int ItemCount => Items.Count;

    public string ItemCountSummaryText =>
        HasActiveFilters && TotalItemCount != ItemCount
            ? $"{ItemCount:N0} / {TotalItemCount:N0} messages"
            : $"{ItemCount:N0} messages";

    public ReadOnlyObservableCollection<InflightPageItemViewModel> Items { get; }

    public string JumpToLatestButtonText =>
        UnseenNewItemsCount > 0
            ? $"Jump to Latest ({UnseenNewItemsCount:N0} new)"
            : "Jump to Latest";

    public string NewPresetName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(CanSaveFilterPreset));
        }
    } = string.Empty;

    public bool CanSaveFilterPreset => !string.IsNullOrWhiteSpace(NewPresetName);

    public bool PayloadCaseSensitive
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    }

    public string PayloadFilterText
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
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    } = string.Empty;

    public bool PayloadUseRegex
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    }

    public int PinnedCount
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasPinnedItems));
        }
    }

    public InflightRetainFilterMode RetainFilterMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(RetainFilterModeIndex));
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = InflightRetainFilterMode.All;

    public int RetainFilterModeIndex
    {
        get => (int)RetainFilterMode;
        set
        {
            var mode = Enum.IsDefined(typeof(InflightRetainFilterMode), value)
                ? (InflightRetainFilterMode)value
                : InflightRetainFilterMode.All;
            RetainFilterMode = mode;
        }
    }

    public InflightPageItemViewModel? SelectedItem
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowNormalDetailView));
            this.RaisePropertyChanged(nameof(ShowEmptyDetailState));
            this.RaisePropertyChanged(nameof(CanToggleDiffView));
            UpdateCorrelationHighlights();
            if (IsDiffViewOpen)
            {
                _swapDiffDirection = false;
                if (DiffBaselineItem is null)
                {
                    _diffLeftOverride = null;
                }

                UpdateDiffView();
            }
        }
    }

    public InflightPageItemViewModel? DiffBaselineItem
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

            this.RaisePropertyChanged(nameof(HasDiffBaseline));
            this.RaisePropertyChanged(nameof(CanToggleDiffView));
            if (IsDiffViewOpen)
            {
                UpdateDiffView();
            }
        }
    }

    public bool HasDiffBaseline => DiffBaselineItem is not null;

    public bool IsDiffViewOpen
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowNormalDetailView));
            this.RaisePropertyChanged(nameof(ShowEmptyDetailState));
            if (value)
            {
                UpdateDiffView();
            }
        }
    }

    public bool ShowNormalDetailView => SelectedItem is not null && !IsDiffViewOpen;

    public bool ShowEmptyDetailState => SelectedItem is null && !IsDiffViewOpen;

    public bool CanToggleDiffView => IsDiffViewOpen || HasDiffBaseline || SelectedItem is not null;

    public bool ShowJumpToLatestButton => !IsAutoScrollEnabled && HasItems;

    public bool ShowPinnedOnly
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    }

    public bool ShowPublishedMessages
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            if (!value && DirectionFilterMode == InflightDirectionFilterMode.PublishedOnly)
            {
                DirectionFilterMode = InflightDirectionFilterMode.All;
            }

            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = true;

    public InflightTimeRangeMode TimeRangeMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TimeRangeModeIndex));
            this.RaisePropertyChanged(nameof(IsCustomTimeRange));
            NotifyFilterMetadataChanged();
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = InflightTimeRangeMode.All;

    public int TimeRangeModeIndex
    {
        get => (int)TimeRangeMode;
        set
        {
            var mode = Enum.IsDefined(typeof(InflightTimeRangeMode), value)
                ? (InflightTimeRangeMode)value
                : InflightTimeRangeMode.All;
            TimeRangeMode = mode;
        }
    }

    public string TopicFilterPlaceholder => TopicMatchMode switch
    {
        InflightTopicMatchMode.MqttWildcard => "MQTT wildcard (e.g. sensors/+/temp or home/#)",
        InflightTopicMatchMode.Regex => "Topic regex (e.g. ^sensors/room\\d+/)",
        _ => "Filter by topic…"
    };

    public InflightTopicMatchMode TopicMatchMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TopicMatchModeIndex));
            this.RaisePropertyChanged(nameof(TopicFilterPlaceholder));
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    } = InflightTopicMatchMode.Substring;

    public int TopicMatchModeIndex
    {
        get => (int)TopicMatchMode;
        set
        {
            var mode = Enum.IsDefined(typeof(InflightTopicMatchMode), value)
                ? (InflightTopicMatchMode)value
                : InflightTopicMatchMode.Substring;
            TopicMatchMode = mode;
        }
    }

    public int TotalItemCount => ItemsSource.Count;

    public int UnseenNewItemsCount
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(JumpToLatestButtonText));
        }
    }

    public string UserPropertyKeyFilter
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
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    } = string.Empty;

    public string UserPropertyValueFilter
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
            NotifyFilterMetadataChanged();
            _debouncedFilterTrigger.OnNext(Unit.Default);
        }
    } = string.Empty;

    public InflightFilterCriteria BuildFilterCriteria()
    {
        return new InflightFilterCriteria
        {
            TopicQuery = FilterText ?? string.Empty,
            TopicMatchMode = TopicMatchMode,
            PayloadQuery = PayloadFilterText,
            PayloadCaseSensitive = PayloadCaseSensitive,
            PayloadUseRegex = PayloadUseRegex,
            IncludeQos0 = IncludeQos0,
            IncludeQos1 = IncludeQos1,
            IncludeQos2 = IncludeQos2,
            RetainMode = RetainFilterMode,
            DirectionMode = DirectionFilterMode,
            PinnedOnly = ShowPinnedOnly,
            UserPropertyKey = UserPropertyKeyFilter,
            UserPropertyValue = UserPropertyValueFilter,
            TimeRangeMode = TimeRangeMode,
            CustomTimeFromText = CustomTimeFromText,
            CustomTimeToText = CustomTimeToText,
            ExcludedTopics = [.. ExcludedTopics]
        };
    }

    public void ApplyFilterCriteria(InflightFilterCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        FilterText = criteria.TopicQuery ?? string.Empty;
        TopicMatchMode = criteria.TopicMatchMode;
        PayloadFilterText = criteria.PayloadQuery ?? string.Empty;
        PayloadCaseSensitive = criteria.PayloadCaseSensitive;
        PayloadUseRegex = criteria.PayloadUseRegex;
        IncludeQos0 = criteria.IncludeQos0;
        IncludeQos1 = criteria.IncludeQos1;
        IncludeQos2 = criteria.IncludeQos2;
        RetainFilterMode = criteria.RetainMode;
        DirectionFilterMode = criteria.DirectionMode;
        ShowPinnedOnly = criteria.PinnedOnly;
        UserPropertyKeyFilter = criteria.UserPropertyKey ?? string.Empty;
        UserPropertyValueFilter = criteria.UserPropertyValue ?? string.Empty;
        TimeRangeMode = criteria.TimeRangeMode;
        CustomTimeFromText = criteria.CustomTimeFromText ?? string.Empty;
        CustomTimeToText = criteria.CustomTimeToText ?? string.Empty;

        _excludedTopicSet.Clear();
        ExcludedTopics.Clear();
        if (criteria.ExcludedTopics is not null)
        {
            foreach (var topic in criteria.ExcludedTopics)
            {
                var trimmed = topic?.Trim();
                if (!string.IsNullOrEmpty(trimmed) && _excludedTopicSet.Add(trimmed))
                {
                    ExcludedTopics.Add(trimmed);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(PayloadFilterText)
            || !IncludeQos0 || !IncludeQos1 || !IncludeQos2
            || !string.IsNullOrWhiteSpace(UserPropertyKeyFilter)
            || !string.IsNullOrWhiteSpace(UserPropertyValueFilter)
            || TimeRangeMode != InflightTimeRangeMode.All)
        {
            IsAdvancedFiltersExpanded = true;
        }

        NotifyExcludedTopicsChanged();
        NotifyFilterMetadataChanged();
        _immediateFilterTrigger.OnNext(Unit.Default);
    }

    public void ClearFilter()
    {
        ApplyFilterCriteria(new InflightFilterCriteria());
    }

    public void NavigateToTopic(string topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return;
        }

        TopicMatchMode = InflightTopicMatchMode.Substring;
        FilterText = topic;
        _immediateFilterTrigger.OnNext(Unit.Default);

        SelectedItem = Items.LastOrDefault(i => string.Equals(i.Topic, topic, StringComparison.Ordinal))
            ?? ItemsSource.Items.LastOrDefault(i => string.Equals(i.Topic, topic, StringComparison.Ordinal))
            ?? Items.LastOrDefault();

        RequestActivation();
    }

    public override void ClearItems()
    {
        ClearCorrelationHighlights();
        DiffBaselineItem = null;
        _diffLeftOverride = null;
        IsDiffViewOpen = false;
        PayloadDiff.SetInputs(null, null, isBaselinePinned: false);
        SelectedItem = null;
        UnseenNewItemsCount = 0;
        PinnedCount = 0;
        base.ClearItems();
        this.RaisePropertyChanged(nameof(TotalItemCount));
        this.RaisePropertyChanged(nameof(ItemCountSummaryText));
    }

    public void ToggleDiffView()
    {
        if (IsDiffViewOpen)
        {
            CloseDiffView();
            return;
        }

        _swapDiffDirection = false;
        IsDiffViewOpen = true;
        UpdateDiffView();
    }

    public void CloseDiffView()
    {
        IsDiffViewOpen = false;
    }

    public void ToggleDiffBaseline(InflightPageItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (ReferenceEquals(DiffBaselineItem, item))
        {
            ClearDiffBaseline();
            return;
        }

        _diffLeftOverride = null;
        _swapDiffDirection = false;
        DiffBaselineItem = item;
    }

    public void ClearDiffBaseline()
    {
        _swapDiffDirection = false;
        DiffBaselineItem = null;
    }

    public void CompareWithBaseline(InflightPageItemViewModel? targetItem)
    {
        if (targetItem is null || DiffBaselineItem is null)
        {
            return;
        }

        _diffLeftOverride = null;
        _swapDiffDirection = false;
        SelectedItem = targetItem;
        IsDiffViewOpen = true;
        UpdateDiffView();
    }

    public void CompareWithPreviousSameTopic(InflightPageItemViewModel? targetItem)
    {
        if (targetItem is null)
        {
            return;
        }

        var previous = FindPreviousMessageForTopic(targetItem);
        _swapDiffDirection = false;
        DiffBaselineItem = null;
        _diffLeftOverride = previous;
        SelectedItem = targetItem;
        IsDiffViewOpen = true;
        UpdateDiffView();
    }

    public void CompareMessages(InflightPageItemViewModel left, InflightPageItemViewModel right, bool pinLeftAsBaseline = false)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        _swapDiffDirection = false;
        if (pinLeftAsBaseline)
        {
            _diffLeftOverride = null;
            DiffBaselineItem = left;
        }
        else
        {
            DiffBaselineItem = null;
            _diffLeftOverride = left;
        }

        SelectedItem = right;
        IsDiffViewOpen = true;
        UpdateDiffView();
    }

    public void SwapDiffSides()
    {
        _swapDiffDirection = !_swapDiffDirection;
        UpdateDiffView();
    }

    public void OpenDiffForMessage(InflightPageItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (HasDiffBaseline && !ReferenceEquals(DiffBaselineItem, item))
        {
            CompareWithBaseline(item);
        }
        else
        {
            CompareWithPreviousSameTopic(item);
        }
    }

    public void PlotMessage(InflightPageItemViewModel? item, DiscoveredPlottableField? specificField = null)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Topic))
        {
            return;
        }

        var topicItems = ItemsSource.Items
            .Where(i => string.Equals(i.Topic, item.Topic, StringComparison.Ordinal))
            .OrderBy(i => i.Number)
            .ToList();
        var seedMessages = topicItems
            .Select(i => (i.Timestamp, i.Message))
            .ToList();
        var seedHistory = topicItems
            .Select(i => (i.Timestamp, i.Payload))
            .ToList();

        if (specificField is not null)
        {
            PlotPayloadRequested?.Invoke(new PlotPayloadRequest(
                item.Topic,
                string.IsNullOrEmpty(specificField.JsonPath) ? null : specificField.JsonPath,
                seedHistory,
                specificField.Kind,
                ChartYAxis.Left,
                ActivatePage: true,
                SeedMessages: seedMessages));
            return;
        }

        // Open the Plot Payload overlay so the user can choose the target chart (or create a new one)
        // and select detected properties or a custom Json.NET JSONPath.
        var targetInfo = TargetChartOptionsProvider?.Invoke();
        OverlayContent = new PlotPayloadDialogViewModel(
            item.Topic,
            item.Payload,
            seedHistory,
            requests =>
            {
                OverlayContent = null;
                foreach (var req in requests)
                {
                    PlotPayloadRequested?.Invoke(req);
                }
            },
            () => OverlayContent = null,
            targetInfo?.Charts,
            targetInfo?.SelectedChartId,
            seedMessages);
    }

    InflightPageItemViewModel? FindPreviousMessageForTopic(InflightPageItemViewModel target)
    {
        InflightPageItemViewModel? best = null;
        foreach (var candidate in ItemsSource.Items)
        {
            if (candidate.Number < target.Number &&
                string.Equals(candidate.Topic, target.Topic, StringComparison.Ordinal))
            {
                if (best is null || candidate.Number > best.Number)
                {
                    best = candidate;
                }
            }
        }

        return best;
    }

    InflightPageItemViewModel? FindPreviousVisibleMessage(InflightPageItemViewModel target)
    {
        var idx = Items.IndexOf(target);
        return idx > 0 ? Items[idx - 1] : null;
    }

    void UpdateDiffView()
    {
        if (!IsDiffViewOpen)
        {
            return;
        }

        var isPinned = DiffBaselineItem is not null;
        var rightItem = SelectedItem;
        InflightPageItemViewModel? leftItem;

        if (isPinned)
        {
            leftItem = DiffBaselineItem;
        }
        else if (_diffLeftOverride is not null)
        {
            leftItem = _diffLeftOverride;
        }
        else if (rightItem is not null)
        {
            leftItem = FindPreviousMessageForTopic(rightItem) ?? FindPreviousVisibleMessage(rightItem);
        }
        else
        {
            leftItem = null;
        }

        if (leftItem is null || rightItem is null)
        {
            PayloadDiff.EmptyStateTitle = "Select a second message to compare";
            PayloadDiff.EmptyStateDescription = "Right-click any message to set it as Diff Baseline (Left), then click another message to compare.";
            PayloadDiff.SetInputs(null, null, isPinned);
            return;
        }

        var leftInput = CreateDiffInput(leftItem);
        var rightInput = CreateDiffInput(rightItem);

        if (_swapDiffDirection)
        {
            PayloadDiff.SetInputs(rightInput, leftInput, isPinned);
        }
        else
        {
            PayloadDiff.SetInputs(leftInput, rightInput, isPinned);
        }
    }

    static PayloadDiffInput CreateDiffInput(InflightPageItemViewModel item) =>
        new(
            Topic: item.Topic,
            Timestamp: item.Timestamp,
            Payload: item.Payload,
            Label: $"#{item.Number} {item.Topic}",
            Message: item.Message,
            Retain: item.Retain);

    public void ExcludeTopic(string topicPattern)
    {
        if (string.IsNullOrWhiteSpace(topicPattern))
        {
            return;
        }

        var normalized = topicPattern.Trim();
        if (!_excludedTopicSet.Add(normalized))
        {
            return;
        }

        ExcludedTopics.Add(normalized);
        NotifyExcludedTopicsChanged();
        NotifyFilterMetadataChanged();
        _immediateFilterTrigger.OnNext(Unit.Default);
    }

    public void ExcludeTopicPrefix(string topic)
    {
        var prefix = InflightFilterMatcher.BuildPrefixPattern(topic);
        if (!string.IsNullOrEmpty(prefix))
        {
            ExcludeTopic(prefix);
        }
    }

    public void RemoveExcludedTopic(string topicPattern)
    {
        if (string.IsNullOrWhiteSpace(topicPattern) || !_excludedTopicSet.Remove(topicPattern))
        {
            return;
        }

        ExcludedTopics.Remove(topicPattern);
        NotifyExcludedTopicsChanged();
        NotifyFilterMetadataChanged();
        _immediateFilterTrigger.OnNext(Unit.Default);
    }

    public void ClearExcludedTopics()
    {
        if (_excludedTopicSet.Count == 0)
        {
            return;
        }

        _excludedTopicSet.Clear();
        ExcludedTopics.Clear();
        NotifyExcludedTopicsChanged();
        NotifyFilterMetadataChanged();
        _immediateFilterTrigger.OnNext(Unit.Default);
    }

    public bool SaveFilterPreset(string? name = null)
    {
        var presetName = (name ?? NewPresetName).Trim();
        if (string.IsNullOrEmpty(presetName))
        {
            return false;
        }

        var preset = new InflightFilterPreset
        {
            Name = presetName,
            Criteria = BuildFilterCriteria()
        };

        var existingIndex = -1;
        for (var i = 0; i < FilterPresets.Count; i++)
        {
            if (string.Equals(FilterPresets[i].Name, presetName, StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
                break;
            }
        }

        if (existingIndex >= 0)
        {
            FilterPresets[existingIndex] = preset;
        }
        else
        {
            FilterPresets.Add(preset);
        }

        if (name is null)
        {
            NewPresetName = string.Empty;
        }

        this.RaisePropertyChanged(nameof(HasFilterPresets));
        return true;
    }

    public void ApplyFilterPreset(InflightFilterPreset? preset)
    {
        if (preset is null)
        {
            return;
        }

        ApplyFilterCriteria(preset.Criteria);
    }

    public void DeleteFilterPreset(InflightFilterPreset? preset)
    {
        if (preset is null)
        {
            return;
        }

        if (FilterPresets.Remove(preset))
        {
            this.RaisePropertyChanged(nameof(HasFilterPresets));
        }
    }

    public void TogglePin(InflightPageItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        item.IsPinned = !item.IsPinned;
        RecalculatePinnedCount();

        if (ShowPinnedOnly)
        {
            _immediateFilterTrigger.OnNext(Unit.Default);
        }
    }

    public bool JumpToCorrelated(InflightPageItemViewModel? source = null)
    {
        var current = source ?? SelectedItem;
        if (current is null)
        {
            return false;
        }

        var correlatedVisible = InflightCorrelationResolver.FindCorrelatedItems(current, Items);
        var (target, _) = InflightCorrelationResolver.ResolveJumpTarget(current, correlatedVisible);
        if (target is null)
        {
            return false;
        }

        SelectedItem = target;
        ScrollToItemRequested?.Invoke(target);
        return true;
    }

    public void PauseAutoScroll()
    {
        IsAutoScrollEnabled = false;
    }

    public void ResumeAutoScroll()
    {
        IsAutoScrollEnabled = true;
        UnseenNewItemsCount = 0;

        if (Items.Count > 0)
        {
            ScrollToItemRequested?.Invoke(Items[^1]);
        }
    }

    public void JumpToLatest()
    {
        ResumeAutoScroll();
    }

    public void ToggleAutoScroll()
    {
        if (IsAutoScrollEnabled)
        {
            PauseAutoScroll();
        }
        else
        {
            ResumeAutoScroll();
        }
    }

    public void ToggleAdvancedFilters()
    {
        IsAdvancedFiltersExpanded = !IsAdvancedFiltersExpanded;
    }

    public void ImportMessages(IList<InflightPageImportedMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var items = new List<InflightPageItemViewModel>(messages.Count);
        foreach (var message in messages)
        {
            items.Add(CreateItemViewModel(message.Message, message.Timestamp, message.Direction));
        }

        ItemsSource.AddRangeAndTrim(items, _mqttClientService.MaxUiItems);
        OnItemsSourceUpdated();
    }

    public Task ExportItems(string path) => _exportService.Export(this, path);

    public Task ImportItems(string path)
    {
        return File.Exists(path) ? _exportService.Import(this, path) : Task.CompletedTask;
    }

    protected override void InsertBatch(IList<InflightPageItemViewModel> batch, int maxUiItems)
    {
        try
        {
            base.InsertBatch(batch, maxUiItems);
            OnItemsSourceUpdated();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error while inserting received MQTT message batch.");
        }
    }

    Func<InflightPageItemViewModel, bool> BuildFilterPredicate()
    {
        var criteria = BuildFilterCriteria();
        if (!ShowPublishedMessages && criteria.DirectionMode == InflightDirectionFilterMode.All)
        {
            criteria.DirectionMode = InflightDirectionFilterMode.ReceivedOnly;
        }

        var matcher = InflightFilterMatcher.Create(criteria, out var validationError);
        FilterValidationError = validationError;
        return matcher.IsMatch;
    }

    InflightPageItemViewModel CreateItemViewModel(
        MqttApplicationMessage applicationMessage,
        DateTime timestamp,
        InflightMessageDirection direction = InflightMessageDirection.Received)
    {
        var counter = Interlocked.Increment(ref _counter);
        var itemViewModel = InflightPageItemViewModelFactory.Create(applicationMessage, counter, timestamp, direction);

        var matchedRule = SubscriptionColorPalette.MatchColorTag(itemViewModel.Topic, Volatile.Read(ref _subscriptionTagRules));
        itemViewModel.ApplySubscriptionTag(matchedRule);

        itemViewModel.ShowDiffButton = true;
        itemViewModel.DiffMessageRequested += (_, _) => OpenDiffForMessage(itemViewModel);
        itemViewModel.ShowPlotButton = true;
        itemViewModel.PlotMessageRequested += (_, _) => PlotMessage(itemViewModel);
        itemViewModel.RepeatMessageRequested += (_, _) => RepeatMessageRequested?.Invoke(itemViewModel);
        itemViewModel.DeleteRetainedMessageRequested += OnDeleteRetainedMessageRequested;
        itemViewModel.TogglePinRequested += (_, _) => TogglePin(itemViewModel);
        itemViewModel.ExcludeExactTopicRequested += (_, _) => ExcludeTopic(itemViewModel.Topic);
        itemViewModel.ExcludeTopicPrefixRequested += (_, _) => ExcludeTopicPrefix(itemViewModel.Topic);
        itemViewModel.JumpToCorrelatedRequested += (_, _) => JumpToCorrelated(itemViewModel);

        return itemViewModel;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        ConnectBufferedStream(
            args,
            e => IsRecordingEnabled &&
                 (!_mqttClientService.IsSysTopicIsolationEnabled ||
                  !e.ApplicationMessage.Topic.StartsWith("$SYS/", StringComparison.Ordinal)),
            e => CreateItemViewModel(e.ApplicationMessage, DateTime.Now, InflightMessageDirection.Received),
            ex => _logger.LogError(ex, "Error in message stream."));
    }

    void OnMessagePublished(MqttApplicationMessage applicationMessage)
    {
        if (applicationMessage is null || !IsRecordingEnabled || !ShowPublishedMessages)
        {
            return;
        }

        if (_mqttClientService.IsSysTopicIsolationEnabled &&
            applicationMessage.Topic.StartsWith("$SYS/", StringComparison.Ordinal))
        {
            return;
        }

        var item = CreateItemViewModel(applicationMessage, DateTime.Now, InflightMessageDirection.Published);
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            InsertBatch([item], _mqttClientService.MaxUiItems);
        });
    }

    void OnVisibleItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is { Count: > 0 })
        {
            if (IsAutoScrollEnabled)
            {
                UnseenNewItemsCount = 0;
                if (Items.Count > 0)
                {
                    ScrollToItemRequested?.Invoke(Items[^1]);
                }
            }
            else
            {
                UnseenNewItemsCount += e.NewItems.Count;
            }
        }
        else if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            if (Items.Count == 0)
            {
                UnseenNewItemsCount = 0;
            }
            else if (IsAutoScrollEnabled)
            {
                ScrollToItemRequested?.Invoke(Items[^1]);
            }
        }

        if (SelectedItem is not null)
        {
            UpdateCorrelationHighlights();
        }
    }

    void OnItemsSourceUpdated()
    {
        this.RaisePropertyChanged(nameof(TotalItemCount));
        this.RaisePropertyChanged(nameof(ItemCountSummaryText));
        if (PinnedCount > 0)
        {
            RecalculatePinnedCount();
        }

        if (SelectedItem is not null)
        {
            UpdateCorrelationHighlights();
        }
    }

    void OnSubscriptionTagsChanged(object? sender, EventArgs e)
    {
        if (_subscriptionsPage is null)
        {
            return;
        }

        var rules = _subscriptionsPage.GetColorTagRules();
        Volatile.Write(ref _subscriptionTagRules, rules);

        foreach (var item in ItemsSource.Items)
        {
            item.ApplySubscriptionTag(SubscriptionColorPalette.MatchColorTag(item.Topic, rules));
        }
    }

    void UpdateCorrelationHighlights()
    {
        ClearCorrelationHighlights();

        var selected = SelectedItem;
        if (selected is null)
        {
            return;
        }

        var correlated = InflightCorrelationResolver.FindCorrelatedItems(selected, Items);
        var (_, label) = InflightCorrelationResolver.ResolveJumpTarget(selected, correlated);

        selected.CorrelatedCount = correlated.Count;
        selected.JumpToCorrelatedLabel = label;
        _lastSelectedForCorrelation = selected;

        foreach (var item in correlated)
        {
            item.IsCorrelatedWithSelected = true;
            _highlightedCorrelatedItems.Add(item);
        }
    }

    void ClearCorrelationHighlights()
    {
        foreach (var item in _highlightedCorrelatedItems)
        {
            item.IsCorrelatedWithSelected = false;
        }

        _highlightedCorrelatedItems.Clear();

        if (_lastSelectedForCorrelation is not null)
        {
            _lastSelectedForCorrelation.CorrelatedCount = 0;
            _lastSelectedForCorrelation = null;
        }
    }

    void RecalculatePinnedCount()
    {
        var count = 0;
        foreach (var item in ItemsSource.Items)
        {
            if (item.IsPinned)
            {
                count++;
            }
        }

        PinnedCount = count;
    }

    void NotifyExcludedTopicsChanged()
    {
        this.RaisePropertyChanged(nameof(HasExcludedTopics));
        this.RaisePropertyChanged(nameof(ExcludedTopicsSummaryText));
    }

    void NotifyFilterMetadataChanged()
    {
        this.RaisePropertyChanged(nameof(ActiveFilterCount));
        this.RaisePropertyChanged(nameof(HasActiveFilters));
        this.RaisePropertyChanged(nameof(ActiveFiltersSummaryText));
        this.RaisePropertyChanged(nameof(ItemCountSummaryText));
    }

    void LoadState(IStateService stateService)
    {
        if (!stateService.TryGet(InflightPageState.Key, out InflightPageState? state) || state is null)
        {
            return;
        }

        ShowPublishedMessages = state.ShowPublishedMessages;

        FilterPresets.Clear();
        if (state.FilterPresets is not null)
        {
            foreach (var preset in state.FilterPresets)
            {
                if (!string.IsNullOrWhiteSpace(preset?.Name))
                {
                    FilterPresets.Add(preset.Clone());
                }
            }
        }

        this.RaisePropertyChanged(nameof(HasFilterPresets));
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        var state = new InflightPageState
        {
            ShowPublishedMessages = ShowPublishedMessages,
            FilterPresets = FilterPresets.Select(static p => p.Clone()).ToList()
        };

        eventArgs.StateService.Set(InflightPageState.Key, state);
    }

    void OnDeleteRetainedMessageRequested(object? sender, EventArgs e)
    {
        var item = (InflightPageItemViewModel)sender!;
        OverlayContent = ProgressIndicatorViewModel.Create($"Deleting retained message...\r\n\r\n{item.Topic}");

        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(item.Topic)
                    .WithQualityOfServiceLevel(item.QualityOfServiceLevel)
                    .WithPayload(ArraySegment<byte>.Empty)
                    .WithRetainFlag()
                    .Build();

                await _mqttClientService.Publish(message, CancellationToken.None);
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
            finally
            {
                OverlayContent = null;
            }
        });
    }
}
