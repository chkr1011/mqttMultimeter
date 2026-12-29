using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace mqttMultimeter.Pages.TopicExplorer;

public partial class TopicExplorerItemView : UserControl
{
    public TopicExplorerItemView()
    {
        InitializeComponent();
        PART_MessagesGrid.AddHandler(PointerPressedEvent, OnMessagesGridPointerPressed, RoutingStrategies.Tunnel);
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
