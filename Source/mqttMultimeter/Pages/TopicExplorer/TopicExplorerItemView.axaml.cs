using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace mqttMultimeter.Pages.TopicExplorer;

public partial class TopicExplorerItemView : UserControl
{
    public TopicExplorerItemView()
    {
        InitializeComponent();
        PART_MessagesGrid.AddHandler(PointerPressedEvent, OnMessagesGridPointerPressed, RoutingStrategies.Tunnel);
        DataContextChanged += OnViewDataContextChanged;
        Loaded += OnViewLoaded;
    }

    void OnViewDataContextChanged(object? sender, EventArgs e) => EnsureGridSelectionSynced();

    void OnViewLoaded(object? sender, RoutedEventArgs e) => EnsureGridSelectionSynced();

    void EnsureGridSelectionSynced()
    {
        if (DataContext is not TopicExplorerItemViewModel vm)
        {
            return;
        }

        vm.EnsureFirstMessageSelected();
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is TopicExplorerItemViewModel current && current.SelectedMessage is not null)
            {
                PART_MessagesGrid.SelectedItem = current.SelectedMessage;
            }
        }, DispatcherPriority.Loaded);
    }

    void OnMessagesGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not TopicExplorerItemViewModel vm)
        {
            return;
        }

        var point = e.GetCurrentPoint(PART_MessagesGrid);
        if (!point.Properties.IsRightButtonPressed)
        {
            return;
        }

        if (e.Source is Visual visual)
        {
            var row = visual as DataGridRow ?? visual.FindAncestorOfType<DataGridRow>();
            if (row?.DataContext is TopicExplorerItemMessageViewModel message)
            {
                vm.SelectedMessage = message;
            }
        }
    }

    void OnContextCompareWithPreviousClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel { SelectedMessage: { } message } vm)
        {
            vm.CompareWithPrevious(message);
        }
    }

    void OnContextTogglePinBaselineClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel { SelectedMessage: { } message } vm)
        {
            vm.TogglePinDiffBaseline(message);
        }
    }

    void OnContextCompareWithBaselineClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel { SelectedMessage: { } message } vm)
        {
            vm.CompareWithBaseline(message);
        }
    }
}
