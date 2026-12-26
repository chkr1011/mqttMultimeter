using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerPageView : UserControl
{
    Grid? _detailOverlay;
    ContentPresenter? _detailContent;
    TreeDataGrid? _treeDataGrid;
    TopicExplorerPageViewModel? _currentVm;

    public TopicExplorerPageView()
    {
        InitializeComponent();
    }

    void OnUnmutePrefixClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prefix } && _currentVm is not null)
        {
            _currentVm.UnmuteSubtree(prefix);
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        _detailOverlay = this.FindControl<Grid>("PART_DetailOverlay");
        _detailContent = this.FindControl<ContentPresenter>("PART_DetailContent");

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

        WireViewModel(DataContext as TopicExplorerPageViewModel);
    }

    void OnTreeDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_currentVm is null)
        {
            return;
        }

        // Avoid double-toggling when the user double-clicks directly on the expander toggle button.
        if (e.Source is Control sourceControl)
        {
            if (sourceControl is ToggleButton || sourceControl.FindAncestorOfType<ToggleButton>() is not null)
            {
                return;
            }

            var row = sourceControl as TreeDataGridRow ?? sourceControl.FindAncestorOfType<TreeDataGridRow>();
            if (row?.Model is TopicExplorerTreeNodeViewModel node)
            {
                _currentVm.ToggleNodeExpanded(node);
                e.Handled = true;
                return;
            }
        }

        if (_currentVm.SelectedNode is { } selectedNode)
        {
            _currentVm.ToggleNodeExpanded(selectedNode);
            e.Handled = true;
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        WireViewModel(DataContext as TopicExplorerPageViewModel);
    }

    void WireViewModel(TopicExplorerPageViewModel? vm)
    {
        if (_currentVm != null)
        {
            _currentVm.PropertyChanged -= OnVmPropertyChanged;
        }

        _currentVm = vm;

        if (_currentVm != null)
        {
            _currentVm.PropertyChanged += OnVmPropertyChanged;
        }

        UpdateDetailPanel(_currentVm?.SelectedItem);
    }

    void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TopicExplorerPageViewModel.SelectedItem))
        {
            UpdateDetailPanel(_currentVm?.SelectedItem);
        }
    }

    void UpdateDetailPanel(TopicExplorerItemViewModel? item)
    {
        if (_detailOverlay != null)
        {
            _detailOverlay.IsVisible = item == null;
        }

        if (_detailContent != null)
        {
            _detailContent.Content = item;
        }
    }
}