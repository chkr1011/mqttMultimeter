using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using DynamicData;
using DynamicData.Binding;
using mqttMultimeter.Common;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerTreeNodeViewModel : BaseViewModel
{
    bool _hasReceivedOwnMessage;

    public TopicExplorerTreeNodeViewModel(string name, TopicExplorerTreeNodeViewModel? parent, TopicExplorerPageViewModel ownerPage)
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Parent = parent;
        FullPath = parent is null ? name : $"{parent.FullPath}/{name}";

        NodesSource.Connect()
            .AutoRefresh(t => t.IsVisibleInTree)
            .Filter(t => t.IsVisibleInTree)
            .Sort(SortExpressionComparer<TopicExplorerTreeNodeViewModel>.Ascending(t => t.Name))
            .Bind(out var nodes)
            .Subscribe();

        Nodes = nodes;

        Item = new TopicExplorerItemViewModel(OwnerPage, FullPath);
        Item.Messages.CollectionChanged += OnMessagesChanged;
    }

    public event EventHandler? MessagesChanged;

    /// <summary>
    /// O(1) child lookup by segment name. Used by the stream-thread trie walk
    /// to resolve / create child nodes without accessing SourceList.Items.
    /// Thread-safe because it may be read from the stream thread while the UI
    /// thread commits changes.
    /// </summary>
    public ConcurrentDictionary<string, TopicExplorerTreeNodeViewModel> ChildLookup { get; } = new();

    public string FullPath { get; }

    public bool IsExpanded
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsVisibleInTree
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool IsMuted
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDirectMatch
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int DescendantTopicCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasDescendantTopics));
            this.RaisePropertyChanged(nameof(DescendantTopicCountTooltip));
        }
    }

    public bool HasDescendantTopics => DescendantTopicCount > 0;

    public string DescendantTopicCountTooltip =>
        DescendantTopicCount == 1
            ? "1 topic in subtree"
            : $"{DescendantTopicCount:N0} topics in subtree";

    public long SubtreeMessageCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSubtreeMessages));
            this.RaisePropertyChanged(nameof(SubtreeMessageCountText));
            this.RaisePropertyChanged(nameof(SubtreeMessageCountTooltip));
        }
    }

    public bool HasSubtreeMessages => SubtreeMessageCount > 0;

    public string SubtreeMessageCountText => FormatCompactCount(SubtreeMessageCount);

    public string SubtreeMessageCountTooltip =>
        SubtreeMessageCount == 1
            ? "1 message received"
            : $"{SubtreeMessageCount:N0} messages received";

    public int RetainedDescendantCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasRetainedInSubtree));
            this.RaisePropertyChanged(nameof(RetainedBadgeText));
            this.RaisePropertyChanged(nameof(RetainedBadgeTooltip));
        }
    }

    public bool HasRetainedInSubtree => RetainedDescendantCount > 0;

    public string RetainedBadgeText =>
        RetainedDescendantCount <= 1 && Item.IsRetained
            ? "R"
            : $"R {RetainedDescendantCount}";

    public string RetainedBadgeTooltip =>
        RetainedDescendantCount == 1
            ? "1 retained topic"
            : $"{RetainedDescendantCount:N0} retained topics in subtree";

    public DateTime? LastActivityTimestamp
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasActivity));
        }
    }

    public bool HasActivity => LastActivityTimestamp.HasValue;

    public string RelativeAgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public TopicExplorerItemViewModel Item { get; }

    public string Name { get; }

    public ReadOnlyObservableCollection<TopicExplorerTreeNodeViewModel> Nodes { get; }

    public SourceList<TopicExplorerTreeNodeViewModel> NodesSource { get; } = new();

    public TopicExplorerPageViewModel OwnerPage { get; }

    public TopicExplorerTreeNodeViewModel? Parent { get; }

    public bool HasReceivedOwnMessage => _hasReceivedOwnMessage;

    /// <summary>
    /// Adds a message to this node and propagates metadata counters up the ancestor chain.
    /// Returns true if this was the first message ever recorded for this topic node.
    /// </summary>
    public bool AddMessage(MqttApplicationMessage message, int maxMessagesPerTopic = 0)
    {
        var wasTopic = _hasReceivedOwnMessage;
        var wasRetained = Item.IsRetained;

        Item.AddMessage(message, maxMessagesPerTopic);

        _hasReceivedOwnMessage = true;
        var isNowRetained = Item.IsRetained;

        var topicDelta = wasTopic ? 0 : 1;
        var retainedDelta = (isNowRetained ? 1 : 0) - (wasRetained ? 1 : 0);
        var timestamp = Item.LastUpdateTimestamp ?? DateTime.Now;

        ApplyActivityDelta(
            descendantTopicDelta: 0,
            messageDelta: 1,
            retainedDelta: retainedDelta,
            timestamp: timestamp);

        Parent?.PropagateToAncestors(topicDelta, messageDelta: 1, retainedDelta: retainedDelta, timestamp: timestamp);

        return !wasTopic;
    }

    public bool MarkRetainedCleared()
    {
        if (!Item.IsRetained)
        {
            return false;
        }

        Item.MarkRetainedCleared();
        ApplyActivityDelta(descendantTopicDelta: 0, messageDelta: 0, retainedDelta: -1, timestamp: null);
        Parent?.PropagateToAncestors(topicDelta: 0, messageDelta: 0, retainedDelta: -1, timestamp: null);
        return true;
    }

    public void RefreshRelativeAge(DateTime now)
    {
        if (LastActivityTimestamp.HasValue)
        {
            RelativeAgeText = RelativeAgeFormatter.Format(LastActivityTimestamp, now);
        }

        Item.RefreshRelativeAge(now);
    }

    public void Clear()
    {
        Item.Clear();
    }

    public void QuickPublish()
    {
        OwnerPage.QuickPublish(FullPath, Item.LatestPayloadText);
    }

    public void MuteSubtree()
    {
        OwnerPage.MuteSubtree(FullPath);
    }

    public void ExpandSubtree()
    {
        OwnerPage.ExpandNodeSubtree(this);
    }

    public void DeleteRetainedInSubtree()
    {
        OwnerPage.RequestDeleteRetainedForNode(this);
    }

    void ApplyActivityDelta(int descendantTopicDelta, long messageDelta, int retainedDelta, DateTime? timestamp)
    {
        if (descendantTopicDelta != 0)
        {
            DescendantTopicCount = Math.Max(0, DescendantTopicCount + descendantTopicDelta);
        }

        if (messageDelta != 0)
        {
            SubtreeMessageCount = Math.Max(0, SubtreeMessageCount + messageDelta);
        }

        if (retainedDelta != 0)
        {
            RetainedDescendantCount = Math.Max(0, RetainedDescendantCount + retainedDelta);
        }

        if (timestamp.HasValue)
        {
            LastActivityTimestamp = timestamp.Value;
            RelativeAgeText = RelativeAgeFormatter.Format(timestamp.Value, timestamp.Value);
        }
    }

    void PropagateToAncestors(int topicDelta, long messageDelta, int retainedDelta, DateTime? timestamp)
    {
        ApplyActivityDelta(topicDelta, messageDelta, retainedDelta, timestamp);
        Parent?.PropagateToAncestors(topicDelta, messageDelta, retainedDelta, timestamp);
    }

    void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Parent?.OnMessagesChanged(sender, e);
        MessagesChanged?.Invoke(sender, e);
    }

    static string FormatCompactCount(long count)
    {
        if (count >= 1_000_000)
        {
            return $"{count / 1_000_000.0:0.#}M";
        }

        if (count >= 10_000)
        {
            return $"{count / 1_000.0:0.#}k";
        }

        return count.ToString("N0");
    }
}
