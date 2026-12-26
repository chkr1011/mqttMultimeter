using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Lightweight, high-density native Avalonia chart control optimized for small spaces
/// such as $SYS KPI cards (40-80 px) and inline table sparklines (20-28 px).
/// </summary>
public sealed class SparklineControl : Control
{
    const double InlineOverlayMinHeight = 34;

    public static readonly StyledProperty<IReadOnlyList<ChartDataPoint>?> PointsProperty =
        AvaloniaProperty.Register<SparklineControl, IReadOnlyList<ChartDataPoint>?>(nameof(Points));

    public static readonly StyledProperty<IReadOnlyList<ChartDataPoint>?> SecondaryPointsProperty =
        AvaloniaProperty.Register<SparklineControl, IReadOnlyList<ChartDataPoint>?>(nameof(SecondaryPoints));

    public static readonly StyledProperty<IBrush?> SecondaryStrokeProperty =
        AvaloniaProperty.Register<SparklineControl, IBrush?>(nameof(SecondaryStroke));

    public static readonly StyledProperty<SparklineMode> ModeProperty =
        AvaloniaProperty.Register<SparklineControl, SparklineMode>(nameof(Mode), SparklineMode.Area);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<SparklineControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> AccentIndexProperty =
        AvaloniaProperty.Register<SparklineControl, int>(nameof(AccentIndex), 1);

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<SparklineControl, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<SparklineControl, double>(nameof(StrokeThickness), 1.75);

    public static readonly StyledProperty<bool> ShowLastPointMarkerProperty =
        AvaloniaProperty.Register<SparklineControl, bool>(nameof(ShowLastPointMarker), true);

    public static readonly StyledProperty<bool> ShowAverageLineProperty =
        AvaloniaProperty.Register<SparklineControl, bool>(nameof(ShowAverageLine));

    public static readonly StyledProperty<bool> ShowMinMaxLabelsProperty =
        AvaloniaProperty.Register<SparklineControl, bool>(nameof(ShowMinMaxLabels));

    public static readonly StyledProperty<double?> MinValueProperty =
        AvaloniaProperty.Register<SparklineControl, double?>(nameof(MinValue));

    public static readonly StyledProperty<double?> MaxValueProperty =
        AvaloniaProperty.Register<SparklineControl, double?>(nameof(MaxValue));

    public static readonly StyledProperty<string?> UnitProperty =
        AvaloniaProperty.Register<SparklineControl, string?>(nameof(Unit));

    public static readonly StyledProperty<bool> InteractiveHoverProperty =
        AvaloniaProperty.Register<SparklineControl, bool>(nameof(InteractiveHover), true);

    double? _hoverX;

    static SparklineControl()
    {
        AffectsRender<SparklineControl>(
            PointsProperty,
            SecondaryPointsProperty,
            SecondaryStrokeProperty,
            ModeProperty,
            StrokeProperty,
            AccentIndexProperty,
            FillProperty,
            StrokeThicknessProperty,
            ShowLastPointMarkerProperty,
            ShowAverageLineProperty,
            ShowMinMaxLabelsProperty,
            MinValueProperty,
            MaxValueProperty,
            UnitProperty,
            InteractiveHoverProperty);
    }

    public SparklineControl()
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

    public IBrush? SecondaryStroke
    {
        get => GetValue(SecondaryStrokeProperty);
        set => SetValue(SecondaryStrokeProperty, value);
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

    public int AccentIndex
    {
        get => GetValue(AccentIndexProperty);
        set => SetValue(AccentIndexProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public bool ShowLastPointMarker
    {
        get => GetValue(ShowLastPointMarkerProperty);
        set => SetValue(ShowLastPointMarkerProperty, value);
    }

    public bool ShowAverageLine
    {
        get => GetValue(ShowAverageLineProperty);
        set => SetValue(ShowAverageLineProperty, value);
    }

    public bool ShowMinMaxLabels
    {
        get => GetValue(ShowMinMaxLabelsProperty);
        set => SetValue(ShowMinMaxLabelsProperty, value);
    }

    public double? MinValue
    {
        get => GetValue(MinValueProperty);
        set => SetValue(MinValueProperty, value);
    }

    public double? MaxValue
    {
        get => GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    public string? Unit
    {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public bool InteractiveHover
    {
        get => GetValue(InteractiveHoverProperty);
        set => SetValue(InteractiveHoverProperty, value);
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

        if (!InteractiveHover)
        {
            return;
        }

        _hoverX = e.GetPosition(this).X;
        UpdateCompactTooltip();
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (_hoverX.HasValue)
        {
            _hoverX = null;
            ToolTip.SetTip(this, null);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 2 || height <= 2)
        {
            return;
        }

        // Transparent hit-test surface so pointer hover works across the full control area.
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, width, height));

        var rawPoints = Points;
        if (rawPoints is null || rawPoints.Count == 0)
        {
            DrawEmptyBaseline(context, width, height);
            return;
        }

        var paletteIndex = ((Math.Max(1, AccentIndex) - 1) % 6) + 1;
        var strokeBrush = Stroke ?? ResolveThemeBrush($"ChartSeries{paletteIndex}Brush", Brushes.DodgerBlue);
        var padX = ShowLastPointMarker ? 4.0 : 1.5;
        var padY = Math.Min(4.0, height * 0.12);
        var plotWidth = Math.Max(1.0, width - padX * 2);
        var plotHeight = Math.Max(1.0, height - padY * 2);

        var maxVisualPoints = Math.Max(2, (int)(plotWidth / 1.5));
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

        ComputeRange(points, secondaryPoints, out var minVal, out var maxVal, out var avgVal);
        var range = maxVal - minVal;

        double MapX(int index) =>
            points.Count == 1
                ? padX + plotWidth
                : padX + (plotWidth * index / (points.Count - 1));

        double MapY(double value)
        {
            if (range <= double.Epsilon)
            {
                return padY + plotHeight * 0.5;
            }

            var normalized = (value - minVal) / range;
            normalized = Math.Clamp(normalized, 0.0, 1.0);
            return padY + plotHeight * (1.0 - normalized);
        }

        if (ShowAverageLine && points.Count >= 2)
        {
            var avgY = MapY(avgVal);
            var gridBrush = ResolveThemeBrush("ChartGridLineBrush", Brushes.Gray);
            var dashPen = new Pen(gridBrush, 1, new DashStyle([3, 3], 0));
            context.DrawLine(dashPen, new Point(padX, avgY), new Point(padX + plotWidth, avgY));
        }

        if (secondaryPoints is { Count: >= 2 })
        {
            var secScreen = new Point[secondaryPoints.Count];
            for (var i = 0; i < secondaryPoints.Count; i++)
            {
                var sx = padX + (plotWidth * i / (secondaryPoints.Count - 1));
                secScreen[i] = new Point(sx, MapY(secondaryPoints[i].Value));
            }

            var secBrush = SecondaryStroke ?? ResolveThemeBrush("AppSubtleForegroundBrush", Brushes.Gray);
            var secPen = new Pen(secBrush, Math.Max(1.0, StrokeThickness - 0.5), new DashStyle([3, 2], 0), PenLineCap.Round, PenLineJoin.Round);
            var secGeometry = BuildLineGeometry(secScreen, SparklineMode.Line);
            context.DrawGeometry(null, secPen, secGeometry);
        }

        if (points.Count == 1)
        {
            var y = MapY(points[0].Value);
            var pen = new Pen(strokeBrush, StrokeThickness, lineCap: PenLineCap.Round);
            context.DrawLine(pen, new Point(padX, y), new Point(padX + plotWidth, y));

            if (ShowLastPointMarker)
            {
                DrawEndpointMarker(context, new Point(padX + plotWidth, y), strokeBrush);
            }
        }
        else
        {
            var screenPoints = new Point[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                screenPoints[i] = new Point(MapX(i), MapY(points[i].Value));
            }

            var lineGeometry = BuildLineGeometry(screenPoints, Mode);

            if (Mode == SparklineMode.Area)
            {
                var areaBrush = Fill ?? CreateDefaultAreaBrush(strokeBrush);
                var areaGeometry = BuildAreaGeometry(screenPoints, padY + plotHeight, Mode);
                context.DrawGeometry(areaBrush, null, areaGeometry);
            }

            var linePen = new Pen(strokeBrush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            context.DrawGeometry(null, linePen, lineGeometry);

            if (ShowLastPointMarker && !_hoverX.HasValue)
            {
                DrawEndpointMarker(context, screenPoints[^1], strokeBrush);
            }

            if (InteractiveHover && _hoverX.HasValue)
            {
                DrawHoverOverlay(context, points, screenPoints, strokeBrush, width, height, padY, plotHeight);
            }
        }

        if (ShowMinMaxLabels && height >= 42 && !_hoverX.HasValue)
        {
            DrawMinMaxLabels(context, minVal, maxVal, width, height);
        }
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }

    void DrawEmptyBaseline(DrawingContext context, double width, double height)
    {
        var gridBrush = ResolveThemeBrush("ChartGridLineBrush", Brushes.Gray);
        var pen = new Pen(gridBrush, 1, new DashStyle([2, 3], 0));
        var midY = height * 0.5;
        context.DrawLine(pen, new Point(2, midY), new Point(width - 2, midY));
    }

    void ComputeRange(
        IReadOnlyList<ChartDataPoint> points,
        IReadOnlyList<ChartDataPoint>? secondaryPoints,
        out double minVal,
        out double maxVal,
        out double avgVal)
    {
        var dataMin = double.MaxValue;
        var dataMax = double.MinValue;
        double sum = 0;

        for (var i = 0; i < points.Count; i++)
        {
            var v = points[i].Value;
            if (v < dataMin) dataMin = v;
            if (v > dataMax) dataMax = v;
            sum += v;
        }

        if (secondaryPoints is not null)
        {
            for (var i = 0; i < secondaryPoints.Count; i++)
            {
                var v = secondaryPoints[i].Value;
                if (v < dataMin) dataMin = v;
                if (v > dataMax) dataMax = v;
            }
        }

        avgVal = sum / points.Count;
        minVal = MinValue ?? dataMin;
        maxVal = MaxValue ?? dataMax;

        if (maxVal < minVal)
        {
            (minVal, maxVal) = (maxVal, minVal);
        }

        // Add subtle vertical breathing room when auto-scaling non-flat series.
        var span = maxVal - minVal;
        if (span > double.Epsilon)
        {
            if (!MinValue.HasValue)
            {
                minVal -= span * 0.06;
            }

            if (!MaxValue.HasValue)
            {
                maxVal += span * 0.06;
            }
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

    static IBrush CreateDefaultAreaBrush(IBrush strokeBrush)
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
                new GradientStop(Color.FromArgb(72, baseColor.R, baseColor.G, baseColor.B), 0),
                new GradientStop(Color.FromArgb(6, baseColor.R, baseColor.G, baseColor.B), 1)
            ]
        };
    }

    void DrawEndpointMarker(DrawingContext context, Point center, IBrush strokeBrush)
    {
        var background = ResolveThemeBrush("AppSurfaceBrush", Brushes.Transparent);
        context.DrawEllipse(background, new Pen(strokeBrush, 1.5), center, 2.75, 2.75);
    }

    void DrawHoverOverlay(
        DrawingContext context,
        IReadOnlyList<ChartDataPoint> points,
        Point[] screenPoints,
        IBrush strokeBrush,
        double width,
        double height,
        double padY,
        double plotHeight)
    {
        var index = FindNearestIndex(screenPoints, _hoverX!.Value);
        var pt = screenPoints[index];
        var sample = points[index];

        var hoverLineBrush = ResolveThemeBrush("ChartHoverLineBrush", Brushes.Gray);
        context.DrawLine(new Pen(hoverLineBrush, 1), new Point(pt.X, padY), new Point(pt.X, padY + plotHeight));

        var bgBrush = ResolveThemeBrush("AppSurfaceBrush", Brushes.Black);
        context.DrawEllipse(strokeBrush, new Pen(bgBrush, 1.5), pt, 3.25, 3.25);

        if (height < InlineOverlayMinHeight)
        {
            return;
        }

        var label = FormatHoverText(sample);
        var fgBrush = ResolveThemeBrush("ChartTooltipForegroundBrush", Brushes.White);
        var formatted = new FormattedText(
            label,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter", FontStyle.Normal, FontWeight.Medium),
            10.5,
            fgBrush);

        const double padH = 5;
        const double padV = 2;
        var boxWidth = formatted.Width + padH * 2;
        var boxHeight = formatted.Height + padV * 2;

        var boxX = pt.X + 6;
        if (boxX + boxWidth > width - 2)
        {
            boxX = Math.Max(2, pt.X - boxWidth - 6);
        }

        var boxY = Math.Clamp(pt.Y - boxHeight * 0.5, 2, Math.Max(2, height - boxHeight - 2));

        var tooltipBg = ResolveThemeBrush("ChartTooltipBackgroundBrush", Brushes.Black);
        var tooltipBorder = ResolveThemeBrush("ChartTooltipBorderBrush", Brushes.Gray);
        var rect = new Rect(boxX, boxY, boxWidth, boxHeight);

        context.DrawRectangle(tooltipBg, new Pen(tooltipBorder, 1), new RoundedRect(rect, 3));
        context.DrawText(formatted, new Point(boxX + padH, boxY + padV));
    }

    void DrawMinMaxLabels(DrawingContext context, double minVal, double maxVal, double width, double height)
    {
        var subtleBrush = ResolveThemeBrush("AppSubtleForegroundBrush", Brushes.Gray);
        var typeface = new Typeface("Inter", FontStyle.Normal, FontWeight.Normal);

        var maxText = new FormattedText(
            FormatCompactValue(maxVal),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            9.5,
            subtleBrush);

        var minText = new FormattedText(
            FormatCompactValue(minVal),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            9.5,
            subtleBrush);

        context.DrawText(maxText, new Point(2, 1));
        context.DrawText(minText, new Point(2, Math.Max(1, height - minText.Height - 1)));
    }

    void UpdateCompactTooltip()
    {
        if (Bounds.Height >= InlineOverlayMinHeight || !_hoverX.HasValue)
        {
            ToolTip.SetTip(this, null);
            return;
        }

        var points = Points;
        if (points is null || points.Count == 0 || Bounds.Width <= 2)
        {
            ToolTip.SetTip(this, null);
            return;
        }

        var ratio = Math.Clamp(_hoverX.Value / Bounds.Width, 0.0, 1.0);
        var index = (int)Math.Round(ratio * (points.Count - 1));
        ToolTip.SetTip(this, FormatHoverText(points[index]));
    }

    string FormatHoverText(ChartDataPoint sample)
    {
        var valueText = FormatCompactValue(sample.Value);
        var unitSuffix = string.IsNullOrWhiteSpace(Unit) ? string.Empty : $" {Unit}";
        var timeText = sample.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        return $"{valueText}{unitSuffix} ({timeText})";
    }

    static string FormatCompactValue(double value)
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

    static int FindNearestIndex(Point[] screenPoints, double x)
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

    IBrush ResolveThemeBrush(string resourceKey, IBrush fallback)
    {
        if (this.TryFindResource(resourceKey, ActualThemeVariant, out var value) && value is IBrush brush)
        {
            return brush;
        }

        return fallback;
    }
}
