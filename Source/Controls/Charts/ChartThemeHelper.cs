using Avalonia.Controls;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

internal static class ChartThemeHelper
{
    public static readonly Typeface NormalTypeface = new("Inter", FontStyle.Normal, FontWeight.Normal);

    public static readonly Typeface MediumTypeface = new("Inter", FontStyle.Normal, FontWeight.Medium);

    public static readonly IDashStyle Dash3x3 = new DashStyle([3, 3], 0);

    public static readonly IDashStyle Dash3x2 = new DashStyle([3, 2], 0);

    public static readonly IDashStyle Dash2x3 = new DashStyle([2, 3], 0);

    public static readonly IDashStyle Dash4x3 = new DashStyle([4, 3], 0);

    public static IBrush ResolveBrush(Control control, string resourceKey, IBrush fallback)
    {
        if (control.TryFindResource(resourceKey, control.ActualThemeVariant, out var value) && value is IBrush brush)
        {
            return brush;
        }

        return fallback;
    }
}
