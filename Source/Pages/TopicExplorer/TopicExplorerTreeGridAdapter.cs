using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;

namespace mqttMultimeter.Pages.TopicExplorer;

internal sealed class TopicExplorerTreeGridAdapter(
    ReadOnlyObservableCollection<TopicExplorerTreeNodeViewModel> visibleRootNodes,
    Action<TopicExplorerTreeNodeViewModel?> onSelectionChanged)
{
    readonly ReadOnlyObservableCollection<TopicExplorerTreeNodeViewModel> _visibleRootNodes = visibleRootNodes;
    readonly Action<TopicExplorerTreeNodeViewModel?> _onSelectionChanged = onSelectionChanged;
    HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel>? _treeSource;

    public HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel> TreeSource => _treeSource ??= BuildTreeSource();

    public void CollapseAll()
    {
        _treeSource?.CollapseAll();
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
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row &&
                ReferenceEquals(row.Model, node))
            {
                row.IsExpanded = !row.IsExpanded;
                node.IsExpanded = row.IsExpanded;
                return;
            }
        }
    }

    public void ExpandMatchingPaths()
    {
        if (_treeSource is null)
        {
            return;
        }

        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row &&
                row.Model.Nodes.Count > 0 &&
                !row.IsExpanded)
            {
                row.IsExpanded = true;
            }
        }
    }

    public bool RevealAndSelectNode(TopicExplorerTreeNodeViewModel targetNode)
    {
        ArgumentNullException.ThrowIfNull(targetNode);

        var path = new List<TopicExplorerTreeNodeViewModel>();
        var current = targetNode;
        while (current is not null)
        {
            path.Add(current);
            current = current.Parent;
        }

        path.Reverse();

        for (var i = 0; i < path.Count - 1; i++)
        {
            path[i].IsExpanded = true;
        }

        if (_treeSource is null)
        {
            return false;
        }

        for (var p = 0; p < path.Count - 1; p++)
        {
            var ancestor = path[p];
            for (var i = 0; i < _treeSource.Rows.Count; i++)
            {
                if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row &&
                    ReferenceEquals(row.Model, ancestor))
                {
                    if (!row.IsExpanded)
                    {
                        row.IsExpanded = true;
                    }

                    break;
                }
            }
        }

        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row &&
                ReferenceEquals(row.Model, targetNode))
            {
                var modelIndexPath = _treeSource.Rows.RowIndexToModelIndex(i);
                _treeSource.RowSelection?.Select(modelIndexPath);
                return true;
            }
        }

        return false;
    }

    public void ExpandSubtree(TopicExplorerTreeNodeViewModel targetNode)
    {
        if (_treeSource is null)
        {
            return;
        }

        // Single forward pass: expanding Rows[i] inserts its immediate children at i + 1,
        // so advancing i expands the entire descendant subtree in O(R) instead of O(N^2).
        var insideSubtree = false;
        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is not HierarchicalRow<TopicExplorerTreeNodeViewModel> row)
            {
                continue;
            }

            if (IsDescendantOrSelf(row.Model, targetNode))
            {
                insideSubtree = true;
                if (!row.IsExpanded && row.Model.Nodes.Count > 0)
                {
                    row.IsExpanded = true;
                    row.Model.IsExpanded = true;
                }
            }
            else if (insideSubtree)
            {
                break;
            }
        }
    }

    public bool RefreshVisibleRowsRelativeAge(DateTime now, TopicExplorerTreeNodeViewModel? selectedNode)
    {
        if (_treeSource is null)
        {
            return false;
        }

        for (var i = 0; i < _treeSource.Rows.Count; i++)
        {
            if (_treeSource.Rows[i] is HierarchicalRow<TopicExplorerTreeNodeViewModel> row)
            {
                row.Model.RefreshRelativeAge(now);
            }
        }

        selectedNode?.RefreshRelativeAge(now);
        return true;
    }

    HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel> BuildTreeSource()
    {
        var source = new HierarchicalTreeDataGridSource<TopicExplorerTreeNodeViewModel>(_visibleRootNodes)
        {
            Columns =
            {
                new HierarchicalExpanderColumn<TopicExplorerTreeNodeViewModel>(
                    new TemplateColumn<TopicExplorerTreeNodeViewModel>(
                        "Topic",
                        "TopicExplorerNodeCell",
                        width: new GridLength(1, GridUnitType.Star)),
                    node => node.Nodes)
            }
        };

        source.RowSelection!.SelectionChanged += (_, _) => _onSelectionChanged(source.RowSelection.SelectedItem);
        return source;
    }

    static bool IsDescendantOrSelf(TopicExplorerTreeNodeViewModel candidate, TopicExplorerTreeNodeViewModel ancestor)
    {
        var current = candidate;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }
}
