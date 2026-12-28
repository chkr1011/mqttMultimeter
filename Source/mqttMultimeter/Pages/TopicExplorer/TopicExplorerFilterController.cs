using System.Collections.ObjectModel;

namespace mqttMultimeter.Pages.TopicExplorer;

internal sealed class TopicExplorerFilterController
{
    readonly HashSet<string> _mutedPrefixSet = new(StringComparer.Ordinal);
    TopicExplorerFilterMatcher? _activeMatcher;
    string[] _mutedPrefixesSnapshot = [];

    public ObservableCollection<string> MutedPrefixes { get; } = [];

    public bool HasMutedSubtrees => MutedPrefixes.Count > 0;

    public string MutedSummaryText =>
        MutedPrefixes.Count == 1
            ? "1 muted subtree"
            : $"{MutedPrefixes.Count} muted subtrees";

    public string[] MutedPrefixesSnapshot => Volatile.Read(ref _mutedPrefixesSnapshot);

    public bool MuteSubtree(string fullPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        normalized = fullPath.Trim();
        if (!_mutedPrefixSet.Add(normalized))
        {
            return false;
        }

        MutedPrefixes.Add(normalized);
        UpdateMutedSnapshot();
        return true;
    }

    public bool UnmuteSubtree(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || !_mutedPrefixSet.Remove(fullPath))
        {
            return false;
        }

        MutedPrefixes.Remove(fullPath);
        UpdateMutedSnapshot();
        return true;
    }

    public bool UnmuteAll()
    {
        if (_mutedPrefixSet.Count == 0)
        {
            return false;
        }

        _mutedPrefixSet.Clear();
        MutedPrefixes.Clear();
        UpdateMutedSnapshot();
        return true;
    }

    public bool TryApplyFilterAndMute(
        IEnumerable<TopicExplorerTreeNodeViewModel> rootNodes,
        string searchText,
        TopicExplorerFilterMode filterMode,
        bool searchPayload,
        bool showRetainedOnly,
        out string? filterError)
    {
        if (!TopicExplorerFilterMatcher.TryCreate(searchText, filterMode, searchPayload, out var matcher, out filterError))
        {
            _activeMatcher = null;
            return false;
        }

        _activeMatcher = matcher;
        var muted = Volatile.Read(ref _mutedPrefixesSnapshot);

        foreach (var root in rootNodes)
        {
            EvaluateVisibilityRecursive(root, matcher, showRetainedOnly, muted, parentMuted: false);
        }

        return true;
    }

    public void UpdateNodeVisibilityOnInsert(TopicExplorerTreeNodeViewModel leaf, bool showRetainedOnly)
    {
        var muted = Volatile.Read(ref _mutedPrefixesSnapshot);
        if (IsTopicMuted(leaf.FullPath, muted))
        {
            leaf.IsMuted = true;
            leaf.IsDirectMatch = false;
            leaf.IsVisibleInTree = false;
            return;
        }

        if (_activeMatcher is null && !showRetainedOnly)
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

        var matchesRetained = !showRetainedOnly || leaf.Item.IsRetained;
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

    public static bool IsTopicMuted(string fullTopic, string[] mutedPrefixes)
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

    void UpdateMutedSnapshot()
    {
        var snapshot = _mutedPrefixSet.Count == 0 ? [] : _mutedPrefixSet.ToArray();
        Volatile.Write(ref _mutedPrefixesSnapshot, snapshot);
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
}
