using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class BrokerDashboardPageView : UserControl
{
    public BrokerDashboardPageView()
    {
        InitializeComponent();
    }

    BrokerDashboardPageViewModel? ViewModel => DataContext as BrokerDashboardPageViewModel;

    void OnKpiCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SysMetricCardViewModel card })
        {
            ViewModel?.OpenCardDetail(card);
        }
    }

    void OnUnpinCardClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SysMetricCardViewModel card })
        {
            ViewModel?.UnpinCard(card);
            e.Handled = true;
        }
    }

    void OnPinRawMetricClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.TogglePinTopic(rawMetric);
            e.Handled = true;
        }
    }

    void OnRawSparklinePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.OpenRawMetricDetail(rawMetric);
            e.Handled = true;
        }
    }

    void OnRawMetricDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.OpenRawMetricDetail(rawMetric);
        }
    }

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
        if (sender is DataGrid { SelectedItem: TrafficProfilerTopicViewModel topic })
        {
            ViewModel?.OpenTrafficTopicDetail(topic);
        }
    }
}
