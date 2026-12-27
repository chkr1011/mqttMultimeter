using Avalonia.Controls;
using Avalonia.Input;

namespace mqttMultimeter.Main;

public sealed partial class MainStatusBarView : UserControl
{
    public MainStatusBarView()
    {
        InitializeComponent();
    }

    void OnUpdateAvailableNotificationPressed(object? _, PointerPressedEventArgs __)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ShowUpdateAvailableDialog();
        }
    }
}
