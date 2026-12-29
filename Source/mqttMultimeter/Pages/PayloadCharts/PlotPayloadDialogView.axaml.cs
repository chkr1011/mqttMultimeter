using Avalonia.Controls;
using Avalonia.Input;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed partial class PlotPayloadDialogView : UserControl
{
    public PlotPayloadDialogView()
    {
        InitializeComponent();
    }

    void OnCustomPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PlotPayloadDialogViewModel { CanExecutePrimaryAction: true } vm)
        {
            vm.ConfirmCustomPath();
            e.Handled = true;
        }
    }
}
