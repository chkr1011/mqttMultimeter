using Avalonia.Controls;
using Avalonia.Interactivity;
using mqttMultimeter.Common;

namespace mqttMultimeter.Pages.Info;

public sealed partial class InfoResourcesSectionView : UserControl
{
    public InfoResourcesSectionView()
    {
        InitializeComponent();
    }

    void OpenUrlFromButtonTag(object? sender, RoutedEventArgs e)
    {
        BrowserLauncher.TryOpenUrl((sender as Button)?.Tag as string);
    }
}
