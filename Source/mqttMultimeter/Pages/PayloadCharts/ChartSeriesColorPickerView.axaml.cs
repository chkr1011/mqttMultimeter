using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed partial class ChartSeriesColorPickerView : UserControl
{
    public ChartSeriesColorPickerView()
    {
        InitializeComponent();
    }

    void OnSwatchClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex } && DataContext is PayloadChartSeriesViewModel series)
        {
            series.SelectColor(hex);
        }
    }
}
