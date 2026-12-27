using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Connection;

public sealed partial class ServerOptionsSectionView : UserControl
{
    public ServerOptionsSectionView()
    {
        InitializeComponent();
    }

    void OnAddWebSocketHeader(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ServerOptionsViewModel serverOptions)
        {
            serverOptions.AddWebSocketHeader();
        }
    }

    void OnRemoveWebSocketHeader(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ServerOptionsViewModel serverOptions &&
            sender is Control { DataContext: WebSocketHeaderItemViewModel header })
        {
            serverOptions.RemoveWebSocketHeader(header);
        }
    }
}
