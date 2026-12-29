using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

    void OnPlotButtonClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TopicExplorerItemViewModel vm)
        {
            return;
        }

        if (!vm.TryQuickPlotOrPrepareFieldPicker())
        {
            FlyoutBase.ShowAttachedFlyout(PART_PlotButton);
        }
    }

    void OnPlotSelectedFieldsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel vm && vm.PlotSelectedFields())
        {
            FlyoutBase.GetAttachedFlyout(PART_PlotButton)?.Hide();
        }
    }

    void OnPlotRawTopicClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel vm)
        {
            vm.PlotRawTopic();
            FlyoutBase.GetAttachedFlyout(PART_PlotButton)?.Hide();
        }
    }

    void OnPlotCustomJsonPathClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TopicExplorerItemViewModel vm && vm.PlotCustomJsonPath())
        {
            FlyoutBase.GetAttachedFlyout(PART_PlotButton)?.Hide();
        }
    }

    void OnCustomPlotJsonPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is TopicExplorerItemViewModel vm && vm.PlotCustomJsonPath())
        {
            FlyoutBase.GetAttachedFlyout(PART_PlotButton)?.Hide();
            e.Handled = true;
        }
    }
}
