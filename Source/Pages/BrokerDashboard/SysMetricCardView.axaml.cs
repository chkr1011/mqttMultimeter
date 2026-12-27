using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class SysMetricCardView : UserControl
{
    public SysMetricCardView()
    {
        InitializeComponent();
    }

    public event Action<SysMetricCardViewModel>? CardPressed;

    public event Action<SysMetricCardViewModel>? UnpinRequested;

    void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is SysMetricCardViewModel card)
        {
            CardPressed?.Invoke(card);
        }
    }

    void OnUnpinClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SysMetricCardViewModel card)
        {
            UnpinRequested?.Invoke(card);
            e.Handled = true;
        }
    }
}
