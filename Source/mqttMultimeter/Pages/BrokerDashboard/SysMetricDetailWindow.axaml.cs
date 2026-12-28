using Avalonia.Controls;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class SysMetricDetailWindow : Window
{
    public SysMetricDetailWindow()
    {
        InitializeComponent();
    }

    public static void ShowDetached(
        Control hostControl,
        SysMetricDetailViewModel detail,
        Action<SysMetricDetailViewModel> onClosed)
    {
        ArgumentNullException.ThrowIfNull(hostControl);
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(onClosed);

        var hostWindow = TopLevel.GetTopLevel(hostControl) as Window;
        var window = new SysMetricDetailWindow
        {
            DataContext = detail
        };

        void OnHostClosing(object? sender, WindowClosingEventArgs e)
        {
            if (!e.Cancel)
            {
                window.Close();
            }
        }

        if (hostWindow is not null)
        {
            hostWindow.Closing += OnHostClosing;
        }

        window.Closed += (_, _) =>
        {
            if (hostWindow is not null)
            {
                hostWindow.Closing -= OnHostClosing;
            }

            onClosed(detail);
        };

        window.Show();
    }
}
