using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace mqttMultimeter.Pages.Settings;

public sealed partial class SettingsPageView : UserControl
{
    public SettingsPageView()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
