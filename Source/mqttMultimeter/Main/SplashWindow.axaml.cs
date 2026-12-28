using Avalonia.Controls;
using mqttMultimeter.Services.Updates;

namespace mqttMultimeter.Main;

public partial class SplashWindow : Window
{
    public SplashWindow()
        : this(AppUpdateService.GetCurrentVersionDisplay())
    {
    }

    public SplashWindow(string? versionDisplay)
    {
        InitializeComponent();

        var versionText = FormatVersionText(versionDisplay);
        VersionTextBlock.Text = versionText;
        VersionTextBlock.IsVisible = !string.IsNullOrEmpty(versionText);
    }

    public static string FormatVersionText(string? versionDisplay)
    {
        if (string.IsNullOrWhiteSpace(versionDisplay))
        {
            return string.Empty;
        }

        var trimmed = versionDisplay.Trim();
        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? trimmed
            : $"v{trimmed}";
    }

    public static TimeSpan CalculateRemainingDelay(TimeSpan elapsed, TimeSpan minimumDuration)
    {
        var remaining = minimumDuration - elapsed;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }
}
