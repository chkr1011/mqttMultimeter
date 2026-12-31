using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed partial class ChartSeriesEditView : UserControl
{
    public ChartSeriesEditView()
    {
        InitializeComponent();
    }

    public event Action<PayloadChartSeriesViewModel>? ApplyRequested;

    void OnApplyClick(object? sender, RoutedEventArgs e)
    {
        TriggerApply();
    }

    void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TriggerApply();
            e.Handled = true;
        }
    }

    void TriggerApply()
    {
        if (DataContext is PayloadChartSeriesViewModel series)
        {
            ApplyRequested?.Invoke(series);
        }
    }
}
