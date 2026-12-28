using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerPageView : UserControl
{
    TreeDataGrid? _treeDataGrid;

    public TopicExplorerPageView()
    {
        InitializeComponent();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        var treeDataGrid = this.FindControl<TreeDataGrid>("PART_Items");
        if (!ReferenceEquals(_treeDataGrid, treeDataGrid))
        {
            if (_treeDataGrid is not null)
            {
                _treeDataGrid.DoubleTapped -= OnTreeDoubleTapped;
            }

            _treeDataGrid = treeDataGrid;
            if (_treeDataGrid is not null)
            {
                _treeDataGrid.DoubleTapped += OnTreeDoubleTapped;
            }
        }
    }

    void OnTreeDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not TopicExplorerPageViewModel viewModel)
        {
            return;
        }

        if (e.Source is Control sourceControl)
        {
            if (sourceControl is ToggleButton || sourceControl.FindAncestorOfType<ToggleButton>() is not null)
            {
                return;
            }

            var row = sourceControl as TreeDataGridRow ?? sourceControl.FindAncestorOfType<TreeDataGridRow>();
            if (row?.Model is TopicExplorerTreeNodeViewModel node)
            {
                viewModel.ToggleNodeExpanded(node);
                e.Handled = true;
                return;
            }
        }

        if (viewModel.SelectedNode is { } selectedNode)
        {
            viewModel.ToggleNodeExpanded(selectedNode);
            e.Handled = true;
        }
    }
}
