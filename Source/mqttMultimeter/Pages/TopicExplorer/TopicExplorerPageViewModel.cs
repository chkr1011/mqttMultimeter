using System.Buffers;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using DynamicData;
using DynamicData.Binding;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerPageViewModel : BasePageViewModel
{
    public const int DefaultMaxMessagesPerTopic = 100;
    public const int DefaultMaxTrackedTopics = 5000;

    readonly IMqttClientService _mqttClientService;
    readonly ILogger<TopicExplorerPageViewModel> _logger;
    readonly TopicExplorerTrieStore _trieStore = new();
    readonly TopicExplorerFilterController _filterController = new();
    readonly TopicExplorerRetainedService _retainedService;
    readonly TopicExplorerTreeGridAdapter _treeGridAdapter;
    readonly CompositeDisposable _subscriptions = new();

    CompositeDisposable _streamCleanup = new();
    DispatcherTimer? _relativeAgeTimer;

    public TopicExplorerPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<TopicExplorerPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger;
        _retainedService = new TopicExplorerRetainedService(mqttClientService);

        _subscriptions.Add(_trieStore.RootNodes.Connect()
            .AutoRefresh(t => t.IsVisibleInTree)
            .Filter(t => t.IsVisibleInTree)
            .Sort(SortExpressionComparer<TopicExplorerTreeNodeViewModel>.Ascending(t => t.Name))
            .Bind(out var bindingData)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(HasNodes));
                this.RaisePropertyChanged(nameof(HasVisibleNodes));
                this.RaisePropertyChanged(nameof(ShowNoMatchesOverlay));
            }));

        Nodes = bindingData;
        _treeGridAdapter = new TopicExplorerTreeGridAdapter(Nodes, selected => SelectedNode = selected);

        _subscriptions.Add(ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                this.WhenAnyValue(x => x.SearchText)
                    .Skip(1)
                    .Throttle(TimeSpan.FromMilliseconds(180)),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(_ => ApplyFilterAndMute()));

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;

        IsRecordingEnabled = true;
    }

    public event Action<InflightPageItemViewModel>? RepeatMessageRequested;

    public event Action<string, string?>? QuickPublishRequested;

    public event Action<PlotPayloadRequest>? PlotPayloadRequested;

    public Func<(IReadOnlyList<PlotTargetChartOption> Charts, Guid? SelectedChartId)>? TargetChartOptionsProvider { get; set; }

    public bool HasNodes => _trieStore.HasNodes;

    public bool HasVisibleNodes => Nodes.Count > 0;

    public bool ShowNoMatchesOverlay => HasNodes && !HasVisibleNodes;

    public bool HighlightChanges
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool IsRecordingEnabled
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReadOnlyObservableCollection<TopicExplorerTreeNodeViewModel> Nodes { get; }

    public ObservableCollection<string> MutedPrefixes => _filterController.MutedPrefixes;

    public bool HasMutedSubtrees => _filterController.HasMutedSubtrees;

    public string MutedSummaryText => _filterController.MutedSummaryText;

    public string SearchText
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSearchText));
            this.RaisePropertyChanged(nameof(IsFilterActive));
        }
    } = string.Empty;

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    public TopicExplorerFilterMode FilterMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FilterModeIndex));
            this.RaisePropertyChanged(nameof(SearchPlaceholder));
            ApplyFilterAndMute();
        }
    } = TopicExplorerFilterMode.Substring;

    public int FilterModeIndex
    {
        get => (int)FilterMode;
        set
        {
            FilterMode = value switch
            {
                1 => TopicExplorerFilterMode.MqttWildcard,
                2 => TopicExplorerFilterMode.Regex,
                _ => TopicExplorerFilterMode.Substring
            };
        }
    }

    public string SearchPlaceholder => FilterMode switch
    {
        TopicExplorerFilterMode.MqttWildcard => "Filter topics (e.g. home/+/temp or sensors/#)...",
        TopicExplorerFilterMode.Regex => "Filter topics with regex (e.g. ^home/.*/temp$)...",
        _ => "Search topics..."
    };

    public bool SearchPayload
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            ApplyFilterAndMute();
        }
    }

    public bool ShowRetainedOnly
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsFilterActive));
            ApplyFilterAndMute();
        }
    }

    public bool IsFilterActive => !string.IsNullOrWhiteSpace(SearchText) || ShowRetainedOnly;

    public string? FilterError
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasFilterError));
        }
    }

    public bool HasFilterError => !string.IsNullOrEmpty(FilterError);

    public int MaxMessagesPerTopic
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 1, 10000);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            _trieStore.EnforceHistoryLimitOnAllNodes(clamped);
        }
    } = DefaultMaxMessagesPerTopic;

    public int MaxTrackedTopics
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 0, 100000);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            if (clamped == 0 || TrackedTopicCount < clamped)
            {
                IsTopicLimitReached = false;
            }
        }
    } = DefaultMaxTrackedTopics;

    public int TrackedTopicCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long TotalReceivedMessages
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int TotalRetainedTopics
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasAnyRetainedTopics));
        }
    }

    public bool HasAnyRetainedTopics => TotalRetainedTopics > 0;

    public bool IsTopicLimitReached
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TopicLimitWarningText));
        }
    }

    public string TopicLimitWarningText =>
        $"Tracked topic limit reached ({MaxTrackedTopics:N0}). Existing topics continue updating, but new topics are ignored.";

    public TopicExplorerItemViewModel? SelectedItem
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public TopicExplorerTreeNodeViewModel? SelectedNode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            field?.Item.EnsureFirstMessageSelected();
            SelectedItem = field?.Item;
            this.RaisePropertyChanged(nameof(HasSelectedNode));
            this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
        }
    }

    public bool HasSelectedNode => SelectedNode is not null;

    public bool CanDeleteRetainedForSelection =>
        SelectedNode?.HasRetainedInSubtree == true || (SelectedNode is null && HasAnyRetainedTopics);

    public HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel> TreeSource => _treeGridAdapter.TreeSource;

    public bool TrackLatestMessageOnly
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Clear()
    {
        _trieStore.Clear();

        TrackedTopicCount = 0;
        TotalReceivedMessages = 0;
        TotalRetainedTopics = 0;
        IsTopicLimitReached = false;
        SelectedNode = null;

        this.RaisePropertyChanged(nameof(HasNodes));
        this.RaisePropertyChanged(nameof(HasVisibleNodes));
        this.RaisePropertyChanged(nameof(ShowNoMatchesOverlay));
        this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
    }

    public void ClearSearch()
    {
        SearchText = string.Empty;
        ShowRetainedOnly = false;
        ApplyFilterAndMute();
    }

    public void NavigateToTopic(string topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return;
        }

        var node = _trieStore.FindNodeByTopic(topic);
        if (node is not null)
        {
            if (HasMutedSubtrees)
            {
                var mutedMatches = _filterController.MutedPrefixesSnapshot
                    .Where(prefix => TopicExplorerFilterController.IsTopicMuted(topic, [prefix]))
                    .ToList();

                foreach (var prefix in mutedMatches)
                {
                    _filterController.UnmuteSubtree(prefix);
                }

                if (mutedMatches.Count > 0)
                {
                    RaiseMutedPropertiesChanged();
                    ApplyFilterAndMute();
                }
            }

            if (!node.IsVisibleInTree && IsFilterActive)
            {
                ClearSearch();
            }

            _treeGridAdapter.RevealAndSelectNode(node);
            SelectedNode = node;
        }
        else
        {
            FilterMode = TopicExplorerFilterMode.Substring;
            ShowRetainedOnly = false;
            SearchText = topic;
            ApplyFilterNow();
        }

        RequestActivation();
    }

    public void ApplyFilterNow() => ApplyFilterAndMute();

    public void CollapseAll() => _treeGridAdapter.CollapseAll();

    public void IncreaseTopicLimit()
    {
        MaxTrackedTopics = MaxTrackedTopics <= 0
            ? DefaultMaxTrackedTopics * 2
            : Math.Min(100000, MaxTrackedTopics + 5000);
    }

    public void MuteSubtree(string fullPath)
    {
        if (!_filterController.MuteSubtree(fullPath, out _))
        {
            return;
        }

        if (SelectedNode is not null &&
            TopicExplorerFilterController.IsTopicMuted(SelectedNode.FullPath, _filterController.MutedPrefixesSnapshot))
        {
            SelectedNode = null;
        }

        RaiseMutedPropertiesChanged();
        ApplyFilterAndMute();
    }

    public void UnmuteSubtree(string fullPath)
    {
        if (!_filterController.UnmuteSubtree(fullPath))
        {
            return;
        }

        RaiseMutedPropertiesChanged();
        ApplyFilterAndMute();
    }

    public void UnmuteAll()
    {
        if (!_filterController.UnmuteAll())
        {
            return;
        }

        RaiseMutedPropertiesChanged();
        ApplyFilterAndMute();
    }

    public void QuickPublish(string topic, string? payload = null)
    {
        if (!string.IsNullOrWhiteSpace(topic))
        {
            QuickPublishRequested?.Invoke(topic, payload);
        }
    }

    public IReadOnlyList<string> GetKnownTopics() => _trieStore.CollectTopicsWithMessages();

    public (byte[] SamplePayload, IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)> SeedMessages)? TryGetTopicPayloadSnapshot(string topic)
    {
        var node = _trieStore.FindNodeByTopic(topic);
        if (node is null || !node.Item.HasMessages)
        {
            return null;
        }

        var messages = node.Item.Messages
            .Select(m => (m.Timestamp, m.InflightItem.Message))
            .ToList();
        var latestPayload = node.Item.SelectedMessage?.InflightItem.Payload
            ?? (messages.Count > 0 ? messages[^1].Message.Payload.ToArray() : []);

        return (latestPayload, messages);
    }

    public void RequestPlot(PlotPayloadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        PlotPayloadRequested?.Invoke(request);
    }

    public void OpenPlotDialog(
        string topic,
        byte[] samplePayload,
        IReadOnlyList<(DateTime Timestamp, byte[] Payload)> seedHistory,
        IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? seedMessages = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        var targetInfo = TargetChartOptionsProvider?.Invoke();
        OverlayContent = new PlotPayloadDialogViewModel(
            topic,
            samplePayload,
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

    public void QuickPublishSelectedNode()
    {
        if (SelectedNode is not null)
        {
            QuickPublish(SelectedNode.FullPath, SelectedNode.Item.LatestPayloadText);
        }
    }

    public void DeleteRetainedMessage(InflightPageItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        DeleteRetainedTopic(item.Topic, item.QualityOfServiceLevel);
    }

    public void DeleteRetainedTopic(string topic, MqttQualityOfServiceLevel qos = MqttQualityOfServiceLevel.AtMostOnce)
    {
        _ = DeleteRetainedTopicAsync(topic, qos);
    }

    public async Task DeleteRetainedTopicAsync(
        string topic,
        MqttQualityOfServiceLevel qos = MqttQualityOfServiceLevel.AtMostOnce,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return;
        }

        OverlayContent = ProgressIndicatorViewModel.Create($"Deleting retained message...\r\n\r\n{topic}");

        try
        {
            await _retainedService.PublishEmptyRetainedAsync(topic, qos, cancellationToken).ConfigureAwait(true);
            var node = _trieStore.FindNodeByTopic(topic);
            if (node is not null)
            {
                DecrementRetainedIfCleared(node);
            }
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
        finally
        {
            OverlayContent = null;
        }
    }

    public void RequestDeleteRetainedForSelection()
    {
        if (SelectedNode is not null)
        {
            RequestDeleteRetainedForNode(SelectedNode);
            return;
        }

        var candidates = TopicExplorerRetainedService.CollectRetainedCandidates(_trieStore.RootNodes.Items);
        if (candidates.Count > 0)
        {
            OpenRecursiveDeleteDialog("#", candidates);
        }
    }

    public void RequestDeleteRetainedForNode(TopicExplorerTreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);

        var candidates = TopicExplorerRetainedService.CollectRetainedCandidates([node]);
        if (candidates.Count == 0)
        {
            return;
        }

        var branchDisplay = node.NodesSource.Count > 0 ? $"{node.FullPath}/#" : node.FullPath;
        OpenRecursiveDeleteDialog(branchDisplay, candidates);
    }

    public void ExpandSelectedTree()
    {
        if (SelectedNode is not null)
        {
            _treeGridAdapter.ExpandSubtree(SelectedNode);
        }
    }

    public void ExpandNodeSubtree(TopicExplorerTreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _treeGridAdapter.ExpandSubtree(node);
    }

    public void ToggleNodeExpanded(TopicExplorerTreeNodeViewModel node) => _treeGridAdapter.ToggleNodeExpanded(node);

    public void RepeatMessage(InflightPageItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        RepeatMessageRequested?.Invoke(item);
    }

    public void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }

    internal void RefreshRelativeAges(DateTime now) => _trieStore.RefreshAllRelativeAges(now);

    void RaiseMutedPropertiesChanged()
    {
        this.RaisePropertyChanged(nameof(HasMutedSubtrees));
        this.RaisePropertyChanged(nameof(MutedSummaryText));
    }

    void OpenRecursiveDeleteDialog(string branchDisplay, IReadOnlyList<RetainedTopicCandidate> candidates)
    {
        var dialog = _retainedService.CreateRecursiveDeleteDialog(branchDisplay, candidates, DecrementRetainedIfCleared);
        dialog.CloseRequested += (_, _) =>
        {
            if (ReferenceEquals(OverlayContent, dialog))
            {
                OverlayContent = null;
            }
        };

        OverlayContent = dialog;
    }

    void DecrementRetainedIfCleared(TopicExplorerTreeNodeViewModel node)
    {
        if (node.MarkRetainedCleared())
        {
            TotalRetainedTopics = Math.Max(0, TotalRetainedTopics - 1);
            this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
        }
    }

    void ApplyFilterAndMute()
    {
        if (!_filterController.TryApplyFilterAndMute(
                _trieStore.RootNodes.Items,
                SearchText,
                FilterMode,
                SearchPayload,
                ShowRetainedOnly,
                out var error))
        {
            FilterError = error;
            return;
        }

        FilterError = null;
        this.RaisePropertyChanged(nameof(HasVisibleNodes));
        this.RaisePropertyChanged(nameof(ShowNoMatchesOverlay));

        if (IsFilterActive)
        {
            _treeGridAdapter.ExpandMatchingPaths();
        }
    }

    void FlushBatchInserts(TopicExplorerBatchInsertResult result)
    {
        foreach (var (sourceList, newNodes) in result.PendingAdds)
        {
            sourceList.Edit(inner => inner.AddRange(newNodes));
        }

        var maxHistory = TrackLatestMessageOnly ? 1 : MaxMessagesPerTopic;
        var newTopicsCount = 0;
        var retainedDelta = 0;

        foreach (var (node, message) in result.MessageUpdates)
        {
            var wasRetained = node.Item.IsRetained;
            if (node.AddMessage(message, maxHistory))
            {
                newTopicsCount++;
            }

            var isNowRetained = node.Item.IsRetained;
            retainedDelta += (isNowRetained ? 1 : 0) - (wasRetained ? 1 : 0);

            _filterController.UpdateNodeVisibilityOnInsert(node, ShowRetainedOnly);
        }

        if (result.MessageUpdates.Count > 0)
        {
            TotalReceivedMessages += result.MessageUpdates.Count;
        }

        if (newTopicsCount > 0)
        {
            TrackedTopicCount += newTopicsCount;
        }

        if (retainedDelta != 0)
        {
            TotalRetainedTopics = Math.Max(0, TotalRetainedTopics + retainedDelta);
            this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
        }

        if (result.TopicLimitReached && !IsTopicLimitReached)
        {
            IsTopicLimitReached = true;
        }

        if (result.PendingAdds.Count > 0)
        {
            this.RaisePropertyChanged(nameof(HasNodes));
            this.RaisePropertyChanged(nameof(HasVisibleNodes));
            this.RaisePropertyChanged(nameof(ShowNoMatchesOverlay));
        }

        if (IsFilterActive && result.MessageUpdates.Count > 0)
        {
            _treeGridAdapter.ExpandMatchingPaths();
        }
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();

        StartRelativeAgeTimer();

        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Select(e => e.ApplicationMessage)
                    .Where(m => !_mqttClientService.IsSysTopicIsolationEnabled ||
                                !m.Topic.StartsWith("$SYS/", StringComparison.Ordinal))
                    .Buffer(TimeSpan.FromMilliseconds(args.BufferMs))
                    .Where(batch => batch.Count > 0)
                    .Select(batch => _trieStore.PrepareBatchInserts(
                        batch,
                        this,
                        IsRecordingEnabled,
                        MaxTrackedTopics,
                        _filterController.MutedPrefixesSnapshot,
                        _logger)),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(
                FlushBatchInserts,
                ex => _logger.LogInsertMessageException(ex));

        _streamCleanup.Add(subscription);
    }

    void OnMessageStreamDisconnected()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
        StopRelativeAgeTimer();
    }

    void StartRelativeAgeTimer()
    {
        if (_relativeAgeTimer is not null)
        {
            return;
        }

        _relativeAgeTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _relativeAgeTimer.Tick += OnRelativeAgeTimerTick;
        _relativeAgeTimer.Start();
    }

    void StopRelativeAgeTimer()
    {
        if (_relativeAgeTimer is null)
        {
            return;
        }

        _relativeAgeTimer.Tick -= OnRelativeAgeTimerTick;
        _relativeAgeTimer.Stop();
        _relativeAgeTimer = null;
    }

    void OnRelativeAgeTimerTick(object? sender, EventArgs e)
    {
        if (!HasNodes)
        {
            return;
        }

        var now = DateTime.Now;
        if (!_treeGridAdapter.RefreshVisibleRowsRelativeAge(now, SelectedNode))
        {
            RefreshRelativeAges(now);
        }
    }
}
