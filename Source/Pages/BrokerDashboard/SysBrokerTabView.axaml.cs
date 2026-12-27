using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class SysBrokerTabView : UserControl
{
    public SysBrokerTabView()
    {
        InitializeComponent();
    }

    BrokerDashboardPageViewModel? ViewModel => DataContext as BrokerDashboardPageViewModel;

    void OnKpiCardPressed(SysMetricCardViewModel card) => ViewModel?.OpenCardDetail(card);

    void OnKpiCardUnpinRequested(SysMetricCardViewModel card) => ViewModel?.UnpinCard(card);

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
}
