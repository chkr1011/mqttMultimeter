using Avalonia.Controls;
using Avalonia.Input;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class TrafficProfilerTabView : UserControl
{
    public TrafficProfilerTabView()
    {
        InitializeComponent();
    }

    public event Action<SysMetricCardViewModel>? CardDetailRequested;

    public event Action<TrafficProfilerTopicViewModel>? TopicDetailRequested;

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
        if (sender is DataGrid { SelectedItem: TrafficProfilerTopicViewModel topic })
        {
            TopicDetailRequested?.Invoke(topic);
        }
    }
}
