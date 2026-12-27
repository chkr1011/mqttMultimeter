using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Selection;
using Avalonia.Threading;
using DynamicData;
using DynamicData.Binding;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerPageViewModel : BasePageViewModel
{
    public const int DefaultMaxMessagesPerTopic = 100;
    public const int DefaultMaxTrackedTopics = 5000;

    /// <summary>
    /// Result of <see cref="PrepareBatchInserts"/> (Phase 1, stream thread).
    /// Carries deferred SourceList additions and the leaf-node / message pairs
    /// for <see cref="FlushBatchInserts"/> (Phase 2, UI thread).
    /// </summary>
    sealed record BatchInsertResult(
        Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>> PendingAdds,
        List<(TopicExplorerTreeNodeViewModel Node, MqttApplicationMessage Message)> MessageUpdates,
        bool TopicLimitReached);

    readonly IMqttClientService _mqttClientService;
    readonly ILogger<TopicExplorerPageViewModel> _logger;

    /// <summary>
    /// O(1) root-level segment lookup. Thread-safe for stream-thread reads.
    /// Each child node carries its own <see cref="TopicExplorerTreeNodeViewModel.ChildLookup"/>
    /// forming a trie so we never need a global flat dictionary.
    /// </summary>
    readonly ConcurrentDictionary<string, TopicExplorerTreeNodeViewModel> _rootLookup = new();
    readonly SourceList<TopicExplorerTreeNodeViewModel> _rootNodes = new();
    readonly HashSet<string> _mutedPrefixSet = new(StringComparer.Ordinal);
    readonly CompositeDisposable _subscriptions = new();

    CompositeDisposable _streamCleanup = new();
    HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel>? _treeSource;
    TopicExplorerFilterMatcher? _activeMatcher;
    DispatcherTimer? _relativeAgeTimer;

    string[] _mutedPrefixesSnapshot = [];
    int _trackedTopicCountBacking;

    public TopicExplorerPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<TopicExplorerPageViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(mqttClientService);

        _mqttClientService = mqttClientService;
        _logger = logger;

        _subscriptions.Add(_rootNodes.Connect()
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

        // Debounce real-time search input so large trees remain responsive while typing.
        _subscriptions.Add(ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                this.WhenAnyValue(x => x.SearchText)
                    .Skip(1)
                    .Throttle(TimeSpan.FromMilliseconds(180)),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(_ => ApplyFilterAndMute()));

        // Subscribe to session events for reactive stream lifecycle
        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;

        // Start recording by default
        IsRecordingEnabled = true;
    }

    public event Action<InflightPageItemViewModel>? RepeatMessageRequested;

    public event Action<string, string?>? QuickPublishRequested;

    public bool HasNodes => _rootNodes.Count > 0;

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

    public ObservableCollection<string> MutedPrefixes { get; } = [];

    public bool HasMutedSubtrees => MutedPrefixes.Count > 0;

    public string MutedSummaryText =>
        MutedPrefixes.Count == 1
            ? "1 muted subtree"
            : $"{MutedPrefixes.Count} muted subtrees";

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
            var mode = value switch
            {
                1 => TopicExplorerFilterMode.MqttWildcard,
                2 => TopicExplorerFilterMode.Regex,
                _ => TopicExplorerFilterMode.Substring
            };
            FilterMode = mode;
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
            EnforceHistoryLimitOnAllNodes(clamped);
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

    /// <summary>
    /// The currently selected item's view model, or null when nothing is selected.
    /// Updated whenever <see cref="SelectedNode"/> changes.
    /// </summary>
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
            SelectedItem = field?.Item;
            this.RaisePropertyChanged(nameof(HasSelectedNode));
            this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
        }
    }

    public bool HasSelectedNode => SelectedNode is not null;

    public bool CanDeleteRetainedForSelection =>
        SelectedNode?.HasRetainedInSubtree == true || (SelectedNode is null && HasAnyRetainedTopics);

    /// <summary>
    /// The HierarchicalTreeDataGridSource backing the TreeDataGrid control.
    /// Built lazily when accessed by the UI thread and kept in sync by observing the root nodes collection.
    /// </summary>
    public HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel> TreeSource => _treeSource ??= BuildTreeSource();

    public bool TrackLatestMessageOnly
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Clear()
    {
        _rootNodes.Clear();
        _rootLookup.Clear();
        Interlocked.Exchange(ref _trackedTopicCountBacking, 0);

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

    public void ApplyFilterNow()
    {
        ApplyFilterAndMute();
    }

    public void CollapseAll()
    {
        _treeSource?.CollapseAll();
    }

    public void IncreaseTopicLimit()
    {
        MaxTrackedTopics = MaxTrackedTopics <= 0 ? DefaultMaxTrackedTopics * 2 : Math.Min(100000, MaxTrackedTopics + 5000);
    }

    public void MuteSubtree(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return;
        }

        var normalized = fullPath.Trim();
        if (!_mutedPrefixSet.Add(normalized))
        {
            return;
        }

        MutedPrefixes.Add(normalized);
        UpdateMutedSnapshot();

        if (SelectedNode is not null && IsTopicMuted(SelectedNode.FullPath, _mutedPrefixesSnapshot))
        {
            SelectedNode = null;
        }

        this.RaisePropertyChanged(nameof(HasMutedSubtrees));
        this.RaisePropertyChanged(nameof(MutedSummaryText));

        ApplyFilterAndMute();
    }

    public void UnmuteSubtree(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return;
        }

        if (!_mutedPrefixSet.Remove(fullPath))
        {
            return;
        }

        MutedPrefixes.Remove(fullPath);
        UpdateMutedSnapshot();

        this.RaisePropertyChanged(nameof(HasMutedSubtrees));
        this.RaisePropertyChanged(nameof(MutedSummaryText));

        ApplyFilterAndMute();
    }

    public void UnmuteAll()
    {
        if (_mutedPrefixSet.Count == 0)
        {
            return;
        }

        _mutedPrefixSet.Clear();
        MutedPrefixes.Clear();
        UpdateMutedSnapshot();

        this.RaisePropertyChanged(nameof(HasMutedSubtrees));
        this.RaisePropertyChanged(nameof(MutedSummaryText));

        ApplyFilterAndMute();
    }

    public void QuickPublish(string topic, string? payload = null)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return;
        }

        QuickPublishRequested?.Invoke(topic, payload);
    }

    public void QuickPublishSelectedNode()
    {
        if (SelectedNode is null)
        {
            return;
        }

        QuickPublish(SelectedNode.FullPath, SelectedNode.Item.LatestPayloadText);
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
            await PublishEmptyRetainedAsync(topic, qos, cancellationToken).ConfigureAwait(true);
            ClearRetainedIndicatorForTopic(topic);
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

        var candidates = CollectRetainedCandidates(_rootNodes.Items);
        if (candidates.Count == 0)
        {
            return;
        }

        OpenRecursiveDeleteDialog("#", candidates);
    }

    public void RequestDeleteRetainedForNode(TopicExplorerTreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);

        var candidates = CollectRetainedCandidates([node]);
        if (candidates.Count == 0)
        {
            return;
        }

        var branchDisplay = node.NodesSource.Count > 0 ? $"{node.FullPath}/#" : node.FullPath;
        OpenRecursiveDeleteDialog(branchDisplay, candidates);
    }

    public void ExpandSelectedTree()
    {
        if (SelectedNode is null)
        {
            return;
        }

        ExpandSubtree(SelectedNode);
    }

    public void ExpandNodeSubtree(TopicExplorerTreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        ExpandSubtree(node);
    }

    public void ToggleNodeExpanded(TopicExplorerTreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (_treeSource is null || node.Nodes.Count == 0)
        {
            return;
        }

        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row
                && row.Model == node)
            {
                row.IsExpanded = !row.IsExpanded;
                node.IsExpanded = row.IsExpanded;
                return;
            }
        }
    }

    public void RepeatMessage(InflightPageItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        RepeatMessageRequested?.Invoke(item);
    }

    public void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }

    internal void RefreshRelativeAges(DateTime now)
    {
        foreach (var root in _rootNodes.Items)
        {
            RefreshRelativeAgesRecursive(root, now);
        }
    }

    void OpenRecursiveDeleteDialog(string branchDisplay, IReadOnlyList<RetainedTopicCandidate> candidates)
    {
        var dialog = new RecursiveDeleteRetainedViewModel(
            branchDisplay,
            candidates,
            (candidate, token) => PublishEmptyRetainedAsync(candidate.Topic, candidate.QualityOfServiceLevel, token),
            node =>
            {
                if (node.MarkRetainedCleared())
                {
                    TotalRetainedTopics = Math.Max(0, TotalRetainedTopics - 1);
                    this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
                }
            });

        dialog.CloseRequested += (_, _) =>
        {
            if (ReferenceEquals(OverlayContent, dialog))
            {
                OverlayContent = null;
            }
        };

        OverlayContent = dialog;
    }

    Task PublishEmptyRetainedAsync(string topic, MqttQualityOfServiceLevel qos, CancellationToken cancellationToken)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithQualityOfServiceLevel(qos)
            .WithRetainFlag(true)
            .WithPayload(ArraySegment<byte>.Empty)
            .Build();

        return _mqttClientService.Publish(message, cancellationToken);
    }

    void ClearRetainedIndicatorForTopic(string topic)
    {
        var node = FindNodeByTopic(topic);
        if (node is not null && node.MarkRetainedCleared())
        {
            TotalRetainedTopics = Math.Max(0, TotalRetainedTopics - 1);
            this.RaisePropertyChanged(nameof(CanDeleteRetainedForSelection));
        }
    }

    TopicExplorerTreeNodeViewModel? FindNodeByTopic(string topic)
    {
        var segments = topic.Split('/');
        TopicExplorerTreeNodeViewModel? current = null;

        foreach (var segment in segments)
        {
            var lookup = current?.ChildLookup ?? _rootLookup;
            if (!lookup.TryGetValue(segment, out var child))
            {
                return null;
            }

            current = child;
        }

        return current;
    }

    static List<RetainedTopicCandidate> CollectRetainedCandidates(IEnumerable<TopicExplorerTreeNodeViewModel> roots)
    {
        var now = DateTime.Now;
        var results = new List<RetainedTopicCandidate>();

        void Walk(TopicExplorerTreeNodeViewModel node)
        {
            if (node.Item.IsRetained)
            {
                var updated = node.Item.LastUpdateTimestamp ?? now;
                results.Add(new RetainedTopicCandidate(
                    node,
                    node.FullPath,
                    node.Item.CurrentPayloadPreview ?? string.Empty,
                    updated,
                    RelativeAgeFormatter.Format(updated, now),
                    node.Item.LatestApplicationMessage?.QualityOfServiceLevel ?? MqttQualityOfServiceLevel.AtMostOnce,
                    node.Item.LatestApplicationMessage));
            }

            foreach (var child in node.NodesSource.Items)
            {
                Walk(child);
            }
        }

        foreach (var root in roots)
        {
            Walk(root);
        }

        results.Sort((a, b) => string.Compare(a.Topic, b.Topic, StringComparison.Ordinal));
        return results;
    }

    void ApplyFilterAndMute()
    {
        if (!TopicExplorerFilterMatcher.TryCreate(SearchText, FilterMode, SearchPayload, out var matcher, out var error))
        {
            _activeMatcher = null;
            FilterError = error;
            return;
        }

        FilterError = null;
        _activeMatcher = matcher;

        var muted = Volatile.Read(ref _mutedPrefixesSnapshot);

        foreach (var root in _rootNodes.Items)
        {
            EvaluateVisibilityRecursive(root, matcher, ShowRetainedOnly, muted, parentMuted: false);
        }

        this.RaisePropertyChanged(nameof(HasVisibleNodes));
        this.RaisePropertyChanged(nameof(ShowNoMatchesOverlay));

        if (IsFilterActive)
        {
            ExpandMatchingPaths();
        }
    }

    static bool EvaluateVisibilityRecursive(
        TopicExplorerTreeNodeViewModel node,
        TopicExplorerFilterMatcher? matcher,
        bool retainedOnly,
        string[] mutedPrefixes,
        bool parentMuted)
    {
        var isMuted = parentMuted || IsPrefixExactMatch(node.FullPath, mutedPrefixes);
        node.IsMuted = isMuted;

        if (isMuted)
        {
            node.IsDirectMatch = false;
            node.IsVisibleInTree = false;
            foreach (var child in node.NodesSource.Items)
            {
                EvaluateVisibilityRecursive(child, matcher, retainedOnly, mutedPrefixes, parentMuted: true);
            }

            return false;
        }

        var anyChildVisible = false;
        foreach (var child in node.NodesSource.Items)
        {
            if (EvaluateVisibilityRecursive(child, matcher, retainedOnly, mutedPrefixes, parentMuted: false))
            {
                anyChildVisible = true;
            }
        }

        if (matcher is null && !retainedOnly)
        {
            node.IsDirectMatch = false;
            node.IsVisibleInTree = true;
            return true;
        }

        var matchesRetained = !retainedOnly || node.Item.IsRetained;
        var matchesQuery = matcher is null || matcher.IsMatch(node.FullPath, node.Item.LatestPayloadText);
        var isDirectMatch = matchesRetained && matchesQuery && (node.HasReceivedOwnMessage || (!retainedOnly && matcher is not null));

        node.IsDirectMatch = isDirectMatch;
        node.IsVisibleInTree = isDirectMatch || anyChildVisible;
        return node.IsVisibleInTree;
    }

    void UpdateNodeVisibilityOnInsert(TopicExplorerTreeNodeViewModel leaf)
    {
        var muted = Volatile.Read(ref _mutedPrefixesSnapshot);
        if (IsTopicMuted(leaf.FullPath, muted))
        {
            leaf.IsMuted = true;
            leaf.IsDirectMatch = false;
            leaf.IsVisibleInTree = false;
            return;
        }

        if (_activeMatcher is null && !ShowRetainedOnly)
        {
            var current = leaf;
            while (current is not null)
            {
                current.IsMuted = false;
                current.IsDirectMatch = false;
                current.IsVisibleInTree = true;
                current = current.Parent;
            }

            return;
        }

        var matchesRetained = !ShowRetainedOnly || leaf.Item.IsRetained;
        var matchesQuery = _activeMatcher is null || _activeMatcher.IsMatch(leaf.FullPath, leaf.Item.LatestPayloadText);
        var isDirectMatch = matchesRetained && matchesQuery;

        leaf.IsDirectMatch = isDirectMatch;

        var hasVisibleChild = false;
        foreach (var child in leaf.NodesSource.Items)
        {
            if (child.IsVisibleInTree)
            {
                hasVisibleChild = true;
                break;
            }
        }

        leaf.IsVisibleInTree = isDirectMatch || hasVisibleChild;

        if (leaf.IsVisibleInTree)
        {
            var ancestor = leaf.Parent;
            while (ancestor is not null)
            {
                ancestor.IsVisibleInTree = true;
                ancestor = ancestor.Parent;
            }
        }
    }

    void ExpandMatchingPaths()
    {
        if (_treeSource is null)
        {
            return;
        }

        // Expand visible parent rows that have visible children so matching leaf topics are shown in context.
        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row
                && row.Model.Nodes.Count > 0
                && !row.IsExpanded)
            {
                row.IsExpanded = true;
            }
        }
    }

    void EnforceHistoryLimitOnAllNodes(int limit)
    {
        void Walk(TopicExplorerTreeNodeViewModel node)
        {
            node.Item.EnforceHistoryLimit(limit);
            foreach (var child in node.NodesSource.Items)
            {
                Walk(child);
            }
        }

        foreach (var root in _rootNodes.Items)
        {
            Walk(root);
        }
    }

    void UpdateMutedSnapshot()
    {
        var snapshot = _mutedPrefixSet.Count == 0 ? [] : _mutedPrefixSet.ToArray();
        Volatile.Write(ref _mutedPrefixesSnapshot, snapshot);
    }

    static bool IsPrefixExactMatch(string fullPath, string[] mutedPrefixes)
    {
        for (var i = 0; i < mutedPrefixes.Length; i++)
        {
            if (string.Equals(fullPath, mutedPrefixes[i], StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    static bool IsTopicMuted(string fullTopic, string[] mutedPrefixes)
    {
        for (var i = 0; i < mutedPrefixes.Length; i++)
        {
            var prefix = mutedPrefixes[i];
            if (string.Equals(fullTopic, prefix, StringComparison.Ordinal))
            {
                return true;
            }

            if (fullTopic.Length > prefix.Length
                && fullTopic[prefix.Length] == '/'
                && fullTopic.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Walks the topic path through the trie (root lookup → child lookups)
    /// creating missing nodes on the fly. New nodes are staged in
    /// <paramref name="pendingAdds"/> for deferred <c>Edit()</c> on the UI thread.
    /// Returns null if the maximum tracked topic cap has been reached for a new topic.
    /// </summary>
    TopicExplorerTreeNodeViewModel? ResolveOrCreateLeaf(
        string[] segments,
        Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>> pendingAdds,
        HashSet<TopicExplorerTreeNodeViewModel> newlyCountedInBatch,
        int maxTrackedTopics,
        ref bool limitReached)
    {
        // Fast check: if a topic cap is active, check whether this topic already exists before creating nodes.
        if (maxTrackedTopics > 0 && Volatile.Read(ref _trackedTopicCountBacking) >= maxTrackedTopics)
        {
            TopicExplorerTreeNodeViewModel? existing = null;
            var foundAll = true;
            for (var i = 0; i < segments.Length; i++)
            {
                var lookup = existing?.ChildLookup ?? _rootLookup;
                if (!lookup.TryGetValue(segments[i], out var next))
                {
                    foundAll = false;
                    break;
                }

                existing = next;
            }

            if (!foundAll || existing is null || (!existing.HasReceivedOwnMessage && !newlyCountedInBatch.Contains(existing)))
            {
                limitReached = true;
                return null;
            }

            return existing;
        }

        TopicExplorerTreeNodeViewModel? current = null;

        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var lookup = current?.ChildLookup ?? _rootLookup;

            if (!lookup.TryGetValue(segment, out var child))
            {
                child = new TopicExplorerTreeNodeViewModel(segment, current, this);
                lookup[segment] = child;

                var target = current?.NodesSource ?? _rootNodes;
                if (!pendingAdds.TryGetValue(target, out var list))
                {
                    list = [];
                    pendingAdds[target] = list;
                }

                list.Add(child);
            }

            current = child;
        }

        if (current is not null && !current.HasReceivedOwnMessage && newlyCountedInBatch.Add(current))
        {
            var newCount = Interlocked.Increment(ref _trackedTopicCountBacking);
            if (maxTrackedTopics > 0 && newCount > maxTrackedTopics)
            {
                Interlocked.Decrement(ref _trackedTopicCountBacking);
                newlyCountedInBatch.Remove(current);
                limitReached = true;
                return null;
            }
        }

        return current;
    }

    /// <summary>
    /// Phase 1 — runs on the stream thread.
    /// Groups messages by first topic segment for cache-friendly trie traversal,
    /// then resolves / creates nodes via <see cref="ResolveOrCreateLeaf"/>.
    /// </summary>
    BatchInsertResult PrepareBatchInserts(IList<MqttApplicationMessage> batch)
    {
        var pendingAdds = new Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>>();
        var messageUpdates = new List<(TopicExplorerTreeNodeViewModel, MqttApplicationMessage)>(batch.Count);
        var newlyCountedInBatch = new HashSet<TopicExplorerTreeNodeViewModel>();
        var limitReached = false;

        if (!IsRecordingEnabled)
        {
            return new(pendingAdds, messageUpdates, false);
        }

        var mutedPrefixes = Volatile.Read(ref _mutedPrefixesSnapshot);
        var maxTrackedTopics = MaxTrackedTopics;

        // Group by first segment so all topics under the same root are
        // processed together, maximising trie-walk cache locality.
        var grouped = batch
            .GroupBy(m =>
            {
                var sep = m.Topic.IndexOf('/');
                return sep < 0 ? m.Topic : m.Topic[..sep];
            });

        // A failing batch is logged once, not once per message.
        var failedCount = 0;
        Exception? firstFailure = null;

        foreach (var group in grouped)
        {
            foreach (var message in group)
            {
                try
                {
                    if (mutedPrefixes.Length > 0 && IsTopicMuted(message.Topic, mutedPrefixes))
                    {
                        continue;
                    }

                    var segments = message.Topic.Split('/');
                    var leaf = ResolveOrCreateLeaf(segments, pendingAdds, newlyCountedInBatch, maxTrackedTopics, ref limitReached);
                    if (leaf is not null)
                    {
                        messageUpdates.Add((leaf, message));
                    }
                }
                catch (Exception exception)
                {
                    failedCount++;
                    firstFailure ??= exception;
                }
            }
        }

        if (firstFailure != null)
        {
            _logger.LogInsertMessagesException(failedCount, firstFailure);
        }

        return new(pendingAdds, messageUpdates, limitReached);
    }

    /// <summary>
    /// Phase 2 — runs on the UI thread.
    /// Flushes deferred SourceList adds via <c>Edit()</c> and applies
    /// message data to target nodes.
    /// </summary>
    void FlushBatchInserts(BatchInsertResult result)
    {
        // Flush all pending adds with a single changeset per SourceList.
        foreach (var (sourceList, newNodes) in result.PendingAdds)
        {
            sourceList.Edit(inner => inner.AddRange(newNodes));
        }

        var trackLatest = TrackLatestMessageOnly;
        var maxHistory = trackLatest ? 1 : MaxMessagesPerTopic;
        var newTopicsCount = 0;
        var retainedDelta = 0;

        foreach (var (node, message) in result.MessageUpdates)
        {
            var wasRetained = node.Item.IsRetained;

            if (trackLatest)
            {
                node.Clear();
            }

            if (node.AddMessage(message, maxHistory))
            {
                newTopicsCount++;
            }

            var isNowRetained = node.Item.IsRetained;
            retainedDelta += (isNowRetained ? 1 : 0) - (wasRetained ? 1 : 0);

            UpdateNodeVisibilityOnInsert(node);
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
            ExpandMatchingPaths();
        }
    }

    HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel> BuildTreeSource()
    {
        var source = new HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel>(Nodes)
        {
            Columns =
            {
                new HierarchicalExpanderColumn<TopicExplorerTreeNodeViewModel>(
                    new TemplateColumn<TopicExplorerTreeNodeViewModel>(
                        "Topic",
                        "TopicExplorerNodeCell",
                        width: new GridLength(1, GridUnitType.Star)),
                    node => node.Nodes),
            },
        };

        source.RowSelection!.SelectionChanged += OnTreeSelectionChanged;
        return source;
    }

    void OnTreeSelectionChanged(object? sender, TreeSelectionModelSelectionChangedEventArgs<TopicExplorerTreeNodeViewModel> e)
    {
        SelectedNode = _treeSource?.RowSelection?.SelectedItem;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();

        StartRelativeAgeTimer();

        // Buffer messages on the stream thread, run Phase 1 (tree walk + node
        // creation) on the stream thread, then Phase 2 (SourceList commits +
        // message application) on the UI thread.
        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Select(e => e.ApplicationMessage)
                    .Where(m => !_mqttClientService.IsSysTopicIsolationEnabled
                                || !m.Topic.StartsWith("$SYS/", StringComparison.Ordinal))
                    .Buffer(TimeSpan.FromMilliseconds(args.BufferMs))
                    .Where(batch => batch.Count > 0)
                    .Select(PrepareBatchInserts),               // Phase 1: stream thread
                RxSchedulers.MainThreadScheduler)
            .Subscribe(
                FlushBatchInserts,                              // Phase 2: UI thread
                ex => _logger.LogMessageStreamException(ex));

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
        if (HasNodes)
        {
            RefreshRelativeAges(DateTime.Now);
        }
    }

    static void RefreshRelativeAgesRecursive(TopicExplorerTreeNodeViewModel node, DateTime now)
    {
        node.RefreshRelativeAge(now);
        foreach (var child in node.NodesSource.Items)
        {
            RefreshRelativeAgesRecursive(child, now);
        }
    }

    /// <summary>
    /// Recursively expands a node's <see cref="HierarchicalRow{TModel}"/> and all
    /// descendant rows via the TreeDataGrid source API. Depth-first traversal
    /// ensures each parent row is expanded (making its children visible in
    /// <see cref="HierarchicalTreeDataGridSource{TModel}.Rows"/>) before we
    /// attempt to expand the children.
    /// </summary>
    void ExpandSubtree(TopicExplorerTreeNodeViewModel node)
    {
        if (_treeSource is null)
        {
            return;
        }

        for (var i = 0; i < TreeSource.Rows.Count; i++)
        {
            if (TreeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row
                && row.Model == node)
            {
                if (!row.IsExpanded && node.Nodes.Count > 0)
                {
                    row.IsExpanded = true;
                }

                break;
            }
        }

        foreach (var child in node.Nodes)
        {
            ExpandSubtree(child);
        }
    }
}

internal static partial class TopicExplorerPageViewModelLogExpressions
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Error, Message = "Failed to insert {Count} MQTT messages into the topic explorer tree. The first error is attached.")]
    public static partial void LogInsertMessagesException(this ILogger<TopicExplorerPageViewModel> logger, int count, Exception exception);

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The topic explorer stopped receiving messages because of an error.")]
    public static partial void LogMessageStreamException(this ILogger<TopicExplorerPageViewModel> logger, Exception exception);
}
