using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

internal static class ChartGeometryBuilder
{
    public static StreamGeometry BuildLineGeometry(Point[] screenPoints, SparklineMode mode)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(screenPoints[0], isFilled: false);

        if (mode == SparklineMode.Stepped)
        {
            for (var i = 1; i < screenPoints.Length; i++)
            {
                ctx.LineTo(new Point(screenPoints[i].X, screenPoints[i - 1].Y));
                ctx.LineTo(screenPoints[i]);
            }
        }
        else
        {
            for (var i = 1; i < screenPoints.Length; i++)
            {
                ctx.LineTo(screenPoints[i]);
            }
        }

        ctx.EndFigure(isClosed: false);
        return geometry;
    }

    public static StreamGeometry BuildAreaGeometry(Point[] screenPoints, double bottomY, SparklineMode mode)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(new Point(screenPoints[0].X, bottomY), isFilled: true);
        ctx.LineTo(screenPoints[0]);

        if (mode == SparklineMode.Stepped)
        {
            for (var i = 1; i < screenPoints.Length; i++)
            {
                ctx.LineTo(new Point(screenPoints[i].X, screenPoints[i - 1].Y));
                ctx.LineTo(screenPoints[i]);
            }
        }
        else
        {
            for (var i = 1; i < screenPoints.Length; i++)
            {
                ctx.LineTo(screenPoints[i]);
            }
        }

        ctx.LineTo(new Point(screenPoints[^1].X, bottomY));
        ctx.EndFigure(isClosed: true);
        return geometry;
    }

    public static IBrush CreateAreaBrush(IBrush strokeBrush, byte topAlpha = 68, byte bottomAlpha = 5)
    {
        var baseColor = strokeBrush is ISolidColorBrush solid
            ? solid.Color
            : Colors.DodgerBlue;

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(topAlpha, baseColor.R, baseColor.G, baseColor.B), 0),
                new GradientStop(Color.FromArgb(bottomAlpha, baseColor.R, baseColor.G, baseColor.B), 1)
            ]
        };
    }

    public static int FindNearestIndex(Point[] screenPoints, double x)
    {
        var bestIndex = 0;
        var bestDist = Math.Abs(screenPoints[0].X - x);

        for (var i = 1; i < screenPoints.Length; i++)
        {
            var dist = Math.Abs(screenPoints[i].X - x);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    public static string FormatCompactAxisValue(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000_000)
        {
            return (value / 1_000_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "G";
        }

        if (abs >= 1_000_000)
        {
            return (value / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }

        if (abs >= 10_000)
        {
            return (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        }

        if (Math.Abs(value - Math.Round(value)) < 0.005)
        {
            return Math.Round(value).ToString("0", CultureInfo.InvariantCulture);
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
