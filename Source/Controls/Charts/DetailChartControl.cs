using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Larger interactive native time-series chart with Y-axis ticks, X-axis timestamps,
/// gridlines, optional secondary comparison series, and crosshair inspection.
/// </summary>
public sealed class DetailChartControl : Control
{
    const double LeftMargin = 58;
    const double RightMargin = 14;
    const double TopMargin = 14;
    const double BottomMargin = 26;

    public static readonly StyledProperty<IReadOnlyList<ChartDataPoint>?> PointsProperty =
        AvaloniaProperty.Register<DetailChartControl, IReadOnlyList<ChartDataPoint>?>(nameof(Points));

    public static readonly StyledProperty<IReadOnlyList<ChartDataPoint>?> SecondaryPointsProperty =
        AvaloniaProperty.Register<DetailChartControl, IReadOnlyList<ChartDataPoint>?>(nameof(SecondaryPoints));

    public static readonly StyledProperty<string?> SecondaryLabelProperty =
        AvaloniaProperty.Register<DetailChartControl, string?>(nameof(SecondaryLabel));

    public static readonly StyledProperty<SparklineMode> ModeProperty =
        AvaloniaProperty.Register<DetailChartControl, SparklineMode>(nameof(Mode), SparklineMode.Area);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<DetailChartControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<string?> UnitProperty =
        AvaloniaProperty.Register<DetailChartControl, string?>(nameof(Unit));

    double? _hoverX;

    static DetailChartControl()
    {
        AffectsRender<DetailChartControl>(
            PointsProperty,
            SecondaryPointsProperty,
            SecondaryLabelProperty,
            ModeProperty,
            StrokeProperty,
            UnitProperty);
    }

    public DetailChartControl()
    {
        ClipToBounds = true;
    }

    public IReadOnlyList<ChartDataPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public IReadOnlyList<ChartDataPoint>? SecondaryPoints
    {
        get => GetValue(SecondaryPointsProperty);
        set => SetValue(SecondaryPointsProperty, value);
    }

    public string? SecondaryLabel
    {
        get => GetValue(SecondaryLabelProperty);
        set => SetValue(SecondaryLabelProperty, value);
    }

    public SparklineMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public string? Unit
    {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _hoverX = e.GetPosition(this).X;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverX.HasValue)
        {
            _hoverX = null;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= LeftMargin + RightMargin + 20 || height <= TopMargin + BottomMargin + 20)
        {
            return;
        }

        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, width, height));

        var plotRect = new Rect(
            LeftMargin,
            TopMargin,
            width - LeftMargin - RightMargin,
            height - TopMargin - BottomMargin);

        var gridBrush = ResolveThemeBrush("ChartGridLineBrush", Brushes.Gray);
        var subtleBrush = ResolveThemeBrush("AppSubtleForegroundBrush", Brushes.Gray);
        var strokeBrush = Stroke ?? ResolveThemeBrush("ChartSeries1Brush", Brushes.DodgerBlue);
        var typeface = new Typeface("Inter", FontStyle.Normal, FontWeight.Normal);

        var rawPoints = Points;
        if (rawPoints is null || rawPoints.Count == 0)
        {
            DrawEmptyMessage(context, plotRect, subtleBrush, typeface);
            return;
        }

        var maxVisualPoints = Math.Max(2, (int)(plotRect.Width / 2.0));
        var points = rawPoints.Count > maxVisualPoints
            ? TimeSeriesRingBuffer.DownsampleLttb(rawPoints, maxVisualPoints)
            : rawPoints;

        var rawSecondary = SecondaryPoints;
        IReadOnlyList<ChartDataPoint>? secondaryPoints = null;
        if (rawSecondary is { Count: >= 2 })
        {
            secondaryPoints = rawSecondary.Count > maxVisualPoints
                ? TimeSeriesRingBuffer.DownsampleLttb(rawSecondary, maxVisualPoints)
                : rawSecondary;
        }

        ComputeNiceRange(points, secondaryPoints, out var minVal, out var maxVal);
        var range = maxVal - minVal;

        double MapX(int index, int count) =>
            count <= 1
                ? plotRect.Right
                : plotRect.Left + plotRect.Width * index / (count - 1);

        double MapY(double value)
        {
            if (range <= double.Epsilon)
            {
                return plotRect.Top + plotRect.Height * 0.5;
            }

            var normalized = Math.Clamp((value - minVal) / range, 0.0, 1.0);
            return plotRect.Top + plotRect.Height * (1.0 - normalized);
        }

        // Draw Y-axis gridlines and tick labels (5 levels).
        const int yTicks = 4;
        var gridPen = new Pen(gridBrush, 1);
        for (var i = 0; i <= yTicks; i++)
        {
            var fraction = (double)i / yTicks;
            var tickValue = minVal + range * (1.0 - fraction);
            var y = plotRect.Top + plotRect.Height * fraction;

            context.DrawLine(gridPen, new Point(plotRect.Left, y), new Point(plotRect.Right, y));

            var label = FormatTickValue(tickValue);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10.5, subtleBrush);
            context.DrawText(ft, new Point(Math.Max(2, plotRect.Left - ft.Width - 6), y - ft.Height * 0.5));
        }

        // Draw X-axis timestamps (start, mid, end).
        DrawXAxisTimestamps(context, points, plotRect, subtleBrush, typeface);

        // Secondary comparison series (e.g. 5min rolling average).
        if (secondaryPoints is { Count: >= 2 })
        {
            var secPts = new Point[secondaryPoints.Count];
            for (var i = 0; i < secondaryPoints.Count; i++)
            {
                secPts[i] = new Point(MapX(i, secondaryPoints.Count), MapY(secondaryPoints[i].Value));
            }

            var secPen = new Pen(subtleBrush, 1.4, new DashStyle([4, 3], 0), PenLineCap.Round, PenLineJoin.Round);
            context.DrawGeometry(null, secPen, BuildLineGeometry(secPts, SparklineMode.Line));
        }

        // Primary series.
        if (points.Count == 1)
        {
            var y = MapY(points[0].Value);
            context.DrawLine(new Pen(strokeBrush, 2), new Point(plotRect.Left, y), new Point(plotRect.Right, y));
            context.DrawEllipse(strokeBrush, null, new Point(plotRect.Right, y), 3.5, 3.5);
            return;
        }

        var screenPoints = new Point[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            screenPoints[i] = new Point(MapX(i, points.Count), MapY(points[i].Value));
        }

        if (Mode == SparklineMode.Area)
        {
            var areaBrush = CreateAreaBrush(strokeBrush);
            context.DrawGeometry(areaBrush, null, BuildAreaGeometry(screenPoints, plotRect.Bottom, Mode));
        }

        var linePen = new Pen(strokeBrush, 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, linePen, BuildLineGeometry(screenPoints, Mode));

        if (_hoverX.HasValue && _hoverX.Value >= plotRect.Left && _hoverX.Value <= plotRect.Right)
        {
            DrawCrosshair(context, points, screenPoints, plotRect, strokeBrush);
        }
        else
        {
            var bg = ResolveThemeBrush("AppSurfaceBrush", Brushes.Black);
            context.DrawEllipse(bg, new Pen(strokeBrush, 2), screenPoints[^1], 3.5, 3.5);
        }
    }

    void DrawCrosshair(
        DrawingContext context,
        IReadOnlyList<ChartDataPoint> points,
        Point[] screenPoints,
        Rect plotRect,
        IBrush strokeBrush)
    {
        var bestIndex = 0;
        var bestDist = Math.Abs(screenPoints[0].X - _hoverX!.Value);
        for (var i = 1; i < screenPoints.Length; i++)
        {
            var dist = Math.Abs(screenPoints[i].X - _hoverX.Value);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIndex = i;
            }
        }

        var pt = screenPoints[bestIndex];
        var sample = points[bestIndex];

        var hoverLineBrush = ResolveThemeBrush("ChartHoverLineBrush", Brushes.Gray);
        var hoverPen = new Pen(hoverLineBrush, 1, new DashStyle([3, 3], 0));
        context.DrawLine(hoverPen, new Point(pt.X, plotRect.Top), new Point(pt.X, plotRect.Bottom));
        context.DrawLine(hoverPen, new Point(plotRect.Left, pt.Y), new Point(plotRect.Right, pt.Y));

        var bgBrush = ResolveThemeBrush("AppSurfaceBrush", Brushes.Black);
        context.DrawEllipse(strokeBrush, new Pen(bgBrush, 2), pt, 4, 4);

        var unitSuffix = string.IsNullOrWhiteSpace(Unit) ? string.Empty : $" {Unit}";
        var valueStr = FormatTickValue(sample.Value);
        var timeStr = sample.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var text = $"{valueStr}{unitSuffix}  ·  {timeStr}";

        var fgBrush = ResolveThemeBrush("ChartTooltipForegroundBrush", Brushes.White);
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.Medium),
            11.5,
            fgBrush);

        const double padH = 8;
        const double padV = 4;
        var boxW = ft.Width + padH * 2;
        var boxH = ft.Height + padV * 2;

        var boxX = pt.X + 10;
        if (boxX + boxW > plotRect.Right)
        {
            boxX = Math.Max(plotRect.Left, pt.X - boxW - 10);
        }

        var boxY = Math.Clamp(pt.Y - boxH * 0.5, plotRect.Top, plotRect.Bottom - boxH);

        var tipBg = ResolveThemeBrush("ChartTooltipBackgroundBrush", Brushes.Black);
        var tipBorder = ResolveThemeBrush("ChartTooltipBorderBrush", Brushes.Gray);
        context.DrawRectangle(tipBg, new Pen(tipBorder, 1), new RoundedRect(new Rect(boxX, boxY, boxW, boxH), 4));
        context.DrawText(ft, new Point(boxX + padH, boxY + padV));
    }

    static void DrawXAxisTimestamps(
        DrawingContext context,
        IReadOnlyList<ChartDataPoint> points,
        Rect plotRect,
        IBrush subtleBrush,
        Typeface typeface)
    {
        var y = plotRect.Bottom + 6;
        int[] indices = points.Count >= 3
            ? [0, points.Count / 2, points.Count - 1]
            : [0, points.Count - 1];

        for (var i = 0; i < indices.Length; i++)
        {
            var idx = indices[i];
            var label = points[idx].Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10.5, subtleBrush);

            double x;
            if (i == 0)
            {
                x = plotRect.Left;
            }
            else if (i == indices.Length - 1)
            {
                x = plotRect.Right - ft.Width;
            }
            else
            {
                x = plotRect.Left + (plotRect.Width - ft.Width) * 0.5;
            }

            context.DrawText(ft, new Point(x, y));
        }
    }

    static void DrawEmptyMessage(DrawingContext context, Rect plotRect, IBrush subtleBrush, Typeface typeface)
    {
        var ft = new FormattedText(
            "Waiting for numeric samples…",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            12,
            subtleBrush);
        context.DrawText(ft, new Point(plotRect.Center.X - ft.Width * 0.5, plotRect.Center.Y - ft.Height * 0.5));
    }

    static void ComputeNiceRange(
        IReadOnlyList<ChartDataPoint> points,
        IReadOnlyList<ChartDataPoint>? secondaryPoints,
        out double minVal,
        out double maxVal)
    {
        minVal = double.MaxValue;
        maxVal = double.MinValue;

        for (var i = 0; i < points.Count; i++)
        {
            var v = points[i].Value;
            if (v < minVal) minVal = v;
            if (v > maxVal) maxVal = v;
        }

        if (secondaryPoints is not null)
        {
            for (var i = 0; i < secondaryPoints.Count; i++)
            {
                var v = secondaryPoints[i].Value;
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }

        var span = maxVal - minVal;
        if (span <= double.Epsilon)
        {
            var delta = Math.Abs(minVal) > 1 ? Math.Abs(minVal) * 0.1 : 1.0;
            minVal -= delta;
            maxVal += delta;
        }
        else
        {
            minVal -= span * 0.08;
            maxVal += span * 0.08;
        }
    }

    static StreamGeometry BuildLineGeometry(Point[] screenPoints, SparklineMode mode)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(screenPoints[0], false);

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

        ctx.EndFigure(false);
        return geometry;
    }

    static StreamGeometry BuildAreaGeometry(Point[] screenPoints, double bottomY, SparklineMode mode)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(new Point(screenPoints[0].X, bottomY), true);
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
        ctx.EndFigure(true);
        return geometry;
    }

    static IBrush CreateAreaBrush(IBrush strokeBrush)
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
                new GradientStop(Color.FromArgb(64, baseColor.R, baseColor.G, baseColor.B), 0),
                new GradientStop(Color.FromArgb(4, baseColor.R, baseColor.G, baseColor.B), 1)
            ]
        };
    }

    static string FormatTickValue(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000_000) return (value / 1_000_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "G";
        if (abs >= 1_000_000) return (value / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        if (abs >= 10_000) return (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        if (Math.Abs(value - Math.Round(value)) < 0.005) return Math.Round(value).ToString("0", CultureInfo.InvariantCulture);
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => InvalidateVisual();

    IBrush ResolveThemeBrush(string resourceKey, IBrush fallback)
    {
        if (this.TryFindResource(resourceKey, ActualThemeVariant, out var value) && value is IBrush brush)
        {
            return brush;
        }

        return fallback;
    }
}
