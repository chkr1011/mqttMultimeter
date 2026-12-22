using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace mqttMultimeter.Pages.Settings;

public sealed partial class UpdateSettingsView : UserControl
{
    public UpdateSettingsView()
    {
        AvaloniaXamlLoader.Load(this);
    }

    void OnCheckIntervalLostFocus(object? sender, RoutedEventArgs e)
    {
        // An empty field keeps the last value, so show it again.
        if (sender is NumericUpDown { Value: null } input && DataContext is UpdateSettingsViewModel viewModel)
        {
            input.SetCurrentValue(NumericUpDown.ValueProperty, viewModel.CheckIntervalHours);
        }
    }
}
