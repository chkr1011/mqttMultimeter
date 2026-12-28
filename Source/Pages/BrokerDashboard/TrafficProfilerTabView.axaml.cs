using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using mqttMultimeter.Controls.Charts;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class TrafficProfilerTabView : UserControl
{
    public TrafficProfilerTabView()
    {
        InitializeComponent();
    }

    public event Action<SysMetricCardViewModel>? CardDetailRequested;

    public event Action<TrafficProfilerTopicViewModel>? TopicDetailRequested;

    TrafficProfilerViewModel? ViewModel => DataContext as TrafficProfilerViewModel;

    void OnKpiCardPressed(SysMetricCardViewModel card) => CardDetailRequested?.Invoke(card);

    void OnTrafficSparklinePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TrafficProfilerTopicViewModel topic })
        {
            TopicDetailRequested?.Invoke(topic);
            e.Handled = true;
        }
    }

    void OnTrafficTopicDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source
            && (source.FindAncestorOfType<Button>(includeSelf: true) is not null
                || source.FindAncestorOfType<SparklineControl>(includeSelf: true) is not null))
        {
            return;
        }

        if (sender is DataGrid { SelectedItem: TrafficProfilerTopicViewModel topic })
        {
            ViewModel?.InspectTopicInExplorer(topic);
        }
    }

    void OnInspectInTopicExplorerClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TrafficProfilerTopicViewModel topic })
        {
            ViewModel?.InspectTopicInExplorer(topic);
            e.Handled = true;
        }
    }

    void OnInspectInInflightClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TrafficProfilerTopicViewModel topic })
        {
            ViewModel?.InspectTopicInInflight(topic);
            e.Handled = true;
        }
    }

    void OnOpenRateChartClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TrafficProfilerTopicViewModel topic })
        {
            TopicDetailRequested?.Invoke(topic);
            e.Handled = true;
        }
    }

    void OnContextInspectInTopicExplorerClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.InspectTopicInExplorer(ViewModel.SelectedTopic);
    }

    void OnContextInspectInInflightClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.InspectTopicInInflight(ViewModel.SelectedTopic);
    }

    void OnContextOpenRateChartClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedTopic is { } topic)
        {
            TopicDetailRequested?.Invoke(topic);
        }
    }

    async void OnContextCopyTopicClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedTopic is not { } topic)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(topic.Topic);
        }
    }
}
