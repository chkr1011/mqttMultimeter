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
    const double MinLeftMargin = 58;
    const double MaxLeftMargin = 110;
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

    public static readonly StyledProperty<Func<double, string>?> ValueFormatterProperty =
        AvaloniaProperty.Register<DetailChartControl, Func<double, string>?>(nameof(ValueFormatter));

    double? _hoverX;

    static DetailChartControl()
    {
        AffectsRender<DetailChartControl>(
            PointsProperty,
            SecondaryPointsProperty,
            SecondaryLabelProperty,
            ModeProperty,
            StrokeProperty,
            UnitProperty,
            ValueFormatterProperty);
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

    public Func<double, string>? ValueFormatter
    {
        get => GetValue(ValueFormatterProperty);
        set => SetValue(ValueFormatterProperty, value);
    }

    internal string FormatAxisValue(double value) =>
        ValueFormatter?.Invoke(value) ?? ChartGeometryBuilder.FormatCompactAxisValue(value);

    internal string FormatTooltipValue(double value)
    {
        var formatted = FormatAxisValue(value);
        return string.IsNullOrWhiteSpace(Unit) ? formatted : $"{formatted} {Unit}";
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
        if (width <= MinLeftMargin + RightMargin + 20 || height <= TopMargin + BottomMargin + 20)
        {
            return;
        }

        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, width, height));

        var gridBrush = ChartThemeHelper.ResolveBrush(this, "ChartGridLineBrush", Brushes.Gray);
        var subtleBrush = ChartThemeHelper.ResolveBrush(this, "AppSubtleForegroundBrush", Brushes.Gray);
        var strokeBrush = Stroke ?? ChartThemeHelper.ResolveBrush(this, "ChartSeries1Brush", Brushes.DodgerBlue);
        var typeface = ChartThemeHelper.NormalTypeface;

        var rawPoints = Points;
        if (rawPoints is null || rawPoints.Count == 0)
        {
            var emptyPlotRect = new Rect(
                MinLeftMargin,
                TopMargin,
                width - MinLeftMargin - RightMargin,
                height - TopMargin - BottomMargin);
            DrawEmptyMessage(context, emptyPlotRect, subtleBrush, typeface);
            return;
        }

        var initialMaxVisualPoints = Math.Max(2, (int)((width - MinLeftMargin - RightMargin) / 2.0));
        var points = rawPoints.Count > initialMaxVisualPoints
            ? LttbDownsampler.Downsample(rawPoints, initialMaxVisualPoints)
            : rawPoints;

        var rawSecondary = SecondaryPoints;
        IReadOnlyList<ChartDataPoint>? secondaryPoints = null;
        if (rawSecondary is { Count: >= 2 })
        {
            secondaryPoints = rawSecondary.Count > initialMaxVisualPoints
                ? LttbDownsampler.Downsample(rawSecondary, initialMaxVisualPoints)
                : rawSecondary;
        }

        ComputeNiceRange(points, secondaryPoints, out var minVal, out var maxVal);
        var range = maxVal - minVal;

        // Pre-format Y-axis ticks so the left margin adapts cleanly to formatted labels (e.g. "50 MB").
        const int yTicks = 4;
        var tickTexts = new FormattedText[yTicks + 1];
        var maxTickWidth = 0d;
        for (var i = 0; i <= yTicks; i++)
        {
            var fraction = (double)i / yTicks;
            var tickValue = minVal + range * (1.0 - fraction);
            var label = FormatAxisValue(tickValue);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10.5, subtleBrush);
            tickTexts[i] = ft;
            if (ft.Width > maxTickWidth)
            {
                maxTickWidth = ft.Width;
            }
        }

        var leftMargin = Math.Clamp(Math.Ceiling(maxTickWidth) + 12, MinLeftMargin, MaxLeftMargin);
        if (width <= leftMargin + RightMargin + 20)
        {
            leftMargin = MinLeftMargin;
        }

        var plotRect = new Rect(
            leftMargin,
            TopMargin,
            width - leftMargin - RightMargin,
            height - TopMargin - BottomMargin);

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
        var gridPen = new Pen(gridBrush, 1);
        for (var i = 0; i <= yTicks; i++)
        {
            var fraction = (double)i / yTicks;
            var y = plotRect.Top + plotRect.Height * fraction;

            context.DrawLine(gridPen, new Point(plotRect.Left, y), new Point(plotRect.Right, y));

            var ft = tickTexts[i];
            context.DrawText(ft, new Point(Math.Max(2, plotRect.Left - ft.Width - 6), y - ft.Height * 0.5));
        }

        DrawXAxisTimestamps(context, points, plotRect, subtleBrush, typeface);

        if (secondaryPoints is { Count: >= 2 })
        {
            var secPts = new Point[secondaryPoints.Count];
            for (var i = 0; i < secondaryPoints.Count; i++)
            {
                secPts[i] = new Point(MapX(i, secondaryPoints.Count), MapY(secondaryPoints[i].Value));
            }

            var secPen = new Pen(subtleBrush, 1.4, ChartThemeHelper.Dash4x3, PenLineCap.Round, PenLineJoin.Round);
            context.DrawGeometry(null, secPen, ChartGeometryBuilder.BuildLineGeometry(secPts, SparklineMode.Line));
        }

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
            var areaBrush = ChartGeometryBuilder.CreateAreaBrush(strokeBrush, topAlpha: 64, bottomAlpha: 4);
            context.DrawGeometry(areaBrush, null, ChartGeometryBuilder.BuildAreaGeometry(screenPoints, plotRect.Bottom, Mode));
        }

        var linePen = new Pen(strokeBrush, 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, linePen, ChartGeometryBuilder.BuildLineGeometry(screenPoints, Mode));

        if (_hoverX.HasValue && _hoverX.Value >= plotRect.Left && _hoverX.Value <= plotRect.Right)
        {
            DrawCrosshair(context, points, screenPoints, plotRect, strokeBrush);
        }
        else
        {
            var bg = ChartThemeHelper.ResolveBrush(this, "AppSurfaceBrush", Brushes.Black);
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
        var bestIndex = ChartGeometryBuilder.FindNearestIndex(screenPoints, _hoverX!.Value);
        var pt = screenPoints[bestIndex];
        var sample = points[bestIndex];

        var hoverLineBrush = ChartThemeHelper.ResolveBrush(this, "ChartHoverLineBrush", Brushes.Gray);
        var hoverPen = new Pen(hoverLineBrush, 1, ChartThemeHelper.Dash3x3);
        context.DrawLine(hoverPen, new Point(pt.X, plotRect.Top), new Point(pt.X, plotRect.Bottom));
        context.DrawLine(hoverPen, new Point(plotRect.Left, pt.Y), new Point(plotRect.Right, pt.Y));

        var bgBrush = ChartThemeHelper.ResolveBrush(this, "AppSurfaceBrush", Brushes.Black);
        context.DrawEllipse(strokeBrush, new Pen(bgBrush, 2), pt, 4, 4);

        var valueWithUnit = FormatTooltipValue(sample.Value);
        var timeStr = sample.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var text = $"{valueWithUnit}  ·  {timeStr}";

        var fgBrush = ChartThemeHelper.ResolveBrush(this, "ChartTooltipForegroundBrush", Brushes.White);
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            ChartThemeHelper.MediumTypeface,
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

        var tipBg = ChartThemeHelper.ResolveBrush(this, "ChartTooltipBackgroundBrush", Brushes.Black);
        var tipBorder = ChartThemeHelper.ResolveBrush(this, "ChartTooltipBorderBrush", Brushes.Gray);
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

        var hasNegative = minVal < 0;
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

        if (!hasNegative && minVal < 0)
        {
            minVal = 0;
        }
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => InvalidateVisual();
}
