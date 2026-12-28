using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using mqttMultimeter.Common;

namespace mqttMultimeter.Pages.Info;

public sealed partial class InfoAboutSectionView : UserControl
{
    public InfoAboutSectionView()
    {
        InitializeComponent();
    }

    void OnLatestVersionClicked(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is InfoPageViewModel viewModel)
        {
            viewModel.HandleLatestVersionClicked();
        }
    }

    void OnOpenHomepage(object? sender, RoutedEventArgs e)
    {
        BrowserLauncher.TryOpenUrl("https://github.com/chkr1011/mqttMultimeter");
    }

    void OnReportBug(object? sender, RoutedEventArgs e)
    {
        BrowserLauncher.TryOpenUrl("https://github.com/chkr1011/mqttMultimeter/issues/new");
    }

    void OnRequestFeature(object? sender, RoutedEventArgs e)
    {
        BrowserLauncher.TryOpenUrl("https://github.com/chkr1011/mqttMultimeter/issues/new");
    }
}
