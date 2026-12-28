using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.BrokerDashboard;

namespace mqttMultimeter.Pages.TrafficProfiler;

public sealed partial class TrafficProfilerPageView : UserControl
{
    TrafficProfilerPageViewModel? _attachedViewModel;

    public TrafficProfilerPageView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    TrafficProfilerPageViewModel? ViewModel => DataContext as TrafficProfilerPageViewModel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachViewModel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    void OnDataContextChanged(object? sender, EventArgs e)
    {
        DetachViewModel();
        if (VisualRoot is not null)
        {
            AttachViewModel();
        }
    }

    void AttachViewModel()
    {
        if (DataContext is not TrafficProfilerPageViewModel vm || ReferenceEquals(_attachedViewModel, vm))
        {
            return;
        }

        DetachViewModel();
        _attachedViewModel = vm;
        _attachedViewModel.DetachDetailWindowRequested += OnDetachDetailWindowRequested;
    }

    void DetachViewModel()
    {
        if (_attachedViewModel is null)
        {
            return;
        }

        _attachedViewModel.DetachDetailWindowRequested -= OnDetachDetailWindowRequested;
        _attachedViewModel = null;
    }

    void OnDetachDetailWindowRequested(SysMetricDetailViewModel detail)
    {
        var viewModel = _attachedViewModel;
        SysMetricDetailWindow.ShowDetached(this, detail, d => viewModel?.RemoveDetachedDetail(d));
    }

    void OnKpiCardPressed(SysMetricCardViewModel card) => ViewModel?.OpenCardDetail(card);

    void OnTrafficSparklinePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TrafficProfilerTopicViewModel topic })
        {
            ViewModel?.OpenTrafficTopicDetail(topic);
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
            ViewModel?.OpenTrafficTopicDetail(topic);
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
            ViewModel.OpenTrafficTopicDetail(topic);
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
