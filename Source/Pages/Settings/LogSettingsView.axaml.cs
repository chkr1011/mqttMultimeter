using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace mqttMultimeter.Pages.Settings;

public sealed partial class LogSettingsView : UserControl
{
    IDisposable? _statusUpdates;

    public LogSettingsView()
    {
        AvaloniaXamlLoader.Load(this);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The status can change at any time, but only matters while it is visible.
        var section = (LogSettingsViewModel)DataContext!;
        section.RefreshStatus();
        _statusUpdates = DispatcherTimer.Run(() =>
        {
            section.RefreshStatus();
            return true;
        }, TimeSpan.FromSeconds(1));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _statusUpdates?.Dispose();

        base.OnDetachedFromVisualTree(e);
    }
}
