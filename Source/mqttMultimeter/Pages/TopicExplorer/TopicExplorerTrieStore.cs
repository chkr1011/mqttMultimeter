using System.Collections.Concurrent;
using DynamicData;
using Microsoft.Extensions.Logging;
using MQTTnet;

namespace mqttMultimeter.Pages.TopicExplorer;

internal sealed record TopicExplorerBatchInsertResult(
    Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>> PendingAdds,
    List<(TopicExplorerTreeNodeViewModel Node, MqttApplicationMessage Message)> MessageUpdates,
    bool TopicLimitReached);

internal sealed class TopicExplorerTrieStore
{
    readonly ConcurrentDictionary<string, TopicExplorerTreeNodeViewModel> _rootLookup = new(StringComparer.Ordinal);
    readonly SourceList<TopicExplorerTreeNodeViewModel> _rootNodes = new();
    int _trackedTopicCountBacking;

    public SourceList<TopicExplorerTreeNodeViewModel> RootNodes => _rootNodes;

    public bool HasNodes => _rootNodes.Count > 0;

    public void Clear()
    {
        _rootNodes.Clear();
        _rootLookup.Clear();
        Interlocked.Exchange(ref _trackedTopicCountBacking, 0);
    }

    public TopicExplorerTreeNodeViewModel? FindNodeByTopic(string topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return null;
        }

        var remaining = topic.AsSpan();
        TopicExplorerTreeNodeViewModel? current = null;

        while (true)
        {
            var slashIndex = remaining.IndexOf('/');
            var segment = slashIndex < 0 ? remaining : remaining[..slashIndex];
            var lookup = (current?.ChildLookup ?? _rootLookup).GetAlternateLookup<ReadOnlySpan<char>>();

            if (!lookup.TryGetValue(segment, out var child))
            {
                return null;
            }

            current = child;
            if (slashIndex < 0)
            {
                return current;
            }

            remaining = remaining[(slashIndex + 1)..];
        }
    }

    public List<string> CollectTopicsWithMessages()
    {
        var results = new List<string>();

        static void Walk(TopicExplorerTreeNodeViewModel node, List<string> list)
        {
            if (node.Item.HasMessages && !string.IsNullOrEmpty(node.FullPath))
            {
                list.Add(node.FullPath);
            }

            foreach (var child in node.NodesSource.Items)
            {
                Walk(child, list);
            }
        }

        foreach (var root in _rootNodes.Items)
        {
            Walk(root, results);
        }

        results.Sort(StringComparer.OrdinalIgnoreCase);
        return results;
    }

    public void EnforceHistoryLimitOnAllNodes(int limit)
    {
        static void Walk(TopicExplorerTreeNodeViewModel node, int historyLimit)
        {
            node.Item.EnforceHistoryLimit(historyLimit);
            foreach (var child in node.NodesSource.Items)
            {
                Walk(child, historyLimit);
            }
        }

        foreach (var root in _rootNodes.Items)
        {
            Walk(root, limit);
        }
    }

    public void RefreshAllRelativeAges(DateTime now)
    {
        static void Walk(TopicExplorerTreeNodeViewModel node, DateTime timestamp)
        {
            node.RefreshRelativeAge(timestamp);
            foreach (var child in node.NodesSource.Items)
            {
                Walk(child, timestamp);
            }
        }

        foreach (var root in _rootNodes.Items)
        {
            Walk(root, now);
        }
    }

    public TopicExplorerBatchInsertResult PrepareBatchInserts(
        IList<MqttApplicationMessage> batch,
        TopicExplorerPageViewModel ownerPage,
        bool isRecordingEnabled,
        int maxTrackedTopics,
        string[] mutedPrefixes,
        ILogger<TopicExplorerPageViewModel> logger)
    {
        var pendingAdds = new Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>>();
        var messageUpdates = new List<(TopicExplorerTreeNodeViewModel, MqttApplicationMessage)>(batch.Count);

        if (!isRecordingEnabled || batch.Count == 0)
        {
            return new(pendingAdds, messageUpdates, false);
        }

        var newlyCountedInBatch = new HashSet<TopicExplorerTreeNodeViewModel>();
        var limitReached = false;

        for (var i = 0; i < batch.Count; i++)
        {
            var message = batch[i];
            try
            {
                var topic = message.Topic;
                if (string.IsNullOrEmpty(topic))
                {
                    continue;
                }

                if (mutedPrefixes.Length > 0 && TopicExplorerFilterController.IsTopicMuted(topic, mutedPrefixes))
                {
                    continue;
                }

                var leaf = ResolveOrCreateLeaf(
                    topic.AsSpan(),
                    ownerPage,
                    pendingAdds,
                    newlyCountedInBatch,
                    maxTrackedTopics,
                    ref limitReached);

                if (leaf is not null)
                {
                    messageUpdates.Add((leaf, message));
                }
            }
            catch (Exception exception)
            {
                logger.LogInsertMessageException(exception);
            }
        }

        return new(pendingAdds, messageUpdates, limitReached);
    }

    TopicExplorerTreeNodeViewModel? ResolveOrCreateLeaf(
        ReadOnlySpan<char> topicSpan,
        TopicExplorerPageViewModel ownerPage,
        Dictionary<SourceList<TopicExplorerTreeNodeViewModel>, List<TopicExplorerTreeNodeViewModel>> pendingAdds,
        HashSet<TopicExplorerTreeNodeViewModel> newlyCountedInBatch,
        int maxTrackedTopics,
        ref bool limitReached)
    {
        if (maxTrackedTopics > 0 && Volatile.Read(ref _trackedTopicCountBacking) >= maxTrackedTopics)
        {
            var existing = FindExistingNode(topicSpan);
            if (existing is null || (!existing.HasReceivedOwnMessage && !newlyCountedInBatch.Contains(existing)))
            {
                limitReached = true;
                return null;
            }

            return existing;
        }

        var remaining = topicSpan;
        TopicExplorerTreeNodeViewModel? current = null;

        while (true)
        {
            var slashIndex = remaining.IndexOf('/');
            var segmentSpan = slashIndex < 0 ? remaining : remaining[..slashIndex];
            var dict = current?.ChildLookup ?? _rootLookup;
            var spanLookup = dict.GetAlternateLookup<ReadOnlySpan<char>>();

            if (!spanLookup.TryGetValue(segmentSpan, out var child))
            {
                var segment = segmentSpan.ToString();
                child = new TopicExplorerTreeNodeViewModel(segment, current, ownerPage);
                dict[segment] = child;

                var target = current?.NodesSource ?? _rootNodes;
                if (!pendingAdds.TryGetValue(target, out var list))
                {
                    list = [];
                    pendingAdds[target] = list;
                }

                list.Add(child);
            }

            current = child;
            if (slashIndex < 0)
            {
                break;
            }

            remaining = remaining[(slashIndex + 1)..];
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

    TopicExplorerTreeNodeViewModel? FindExistingNode(ReadOnlySpan<char> topicSpan)
    {
        var remaining = topicSpan;
        TopicExplorerTreeNodeViewModel? current = null;

        while (true)
        {
            var slashIndex = remaining.IndexOf('/');
            var segmentSpan = slashIndex < 0 ? remaining : remaining[..slashIndex];
            var spanLookup = (current?.ChildLookup ?? _rootLookup).GetAlternateLookup<ReadOnlySpan<char>>();

            if (!spanLookup.TryGetValue(segmentSpan, out var next))
            {
                return null;
            }

            current = next;
            if (slashIndex < 0)
            {
                return current;
            }

            remaining = remaining[(slashIndex + 1)..];
        }
    }
}
