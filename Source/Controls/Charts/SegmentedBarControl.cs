using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Compact horizontal distribution bar (e.g. inbound vs. outbound traffic or QoS breakdown).
/// </summary>
public sealed class SegmentedBarControl : Control
{
    static readonly string[] DefaultPaletteKeys =
    [
        "ChartSeries1Brush",
        "ChartSeries2Brush",
        "ChartSeries3Brush",
        "ChartSeries4Brush",
        "ChartSeries5Brush",
        "ChartSeries6Brush"
    ];

    public static readonly StyledProperty<IReadOnlyList<SegmentedBarSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<SegmentedBarControl, IReadOnlyList<SegmentedBarSegment>?>(nameof(Segments));

    public static readonly StyledProperty<double> BarHeightProperty =
        AvaloniaProperty.Register<SegmentedBarControl, double>(nameof(BarHeight), 10);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<SegmentedBarControl, double>(nameof(CornerRadius), 4);

    public static readonly StyledProperty<bool> ShowLegendProperty =
        AvaloniaProperty.Register<SegmentedBarControl, bool>(nameof(ShowLegend), true);

    static SegmentedBarControl()
    {
        AffectsRender<SegmentedBarControl>(
            SegmentsProperty,
            BarHeightProperty,
            CornerRadiusProperty,
            ShowLegendProperty);

        AffectsMeasure<SegmentedBarControl>(
            BarHeightProperty,
            ShowLegendProperty);
    }

    public IReadOnlyList<SegmentedBarSegment>? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public double BarHeight
    {
        get => GetValue(BarHeightProperty);
        set => SetValue(BarHeightProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public bool ShowLegend
    {
        get => GetValue(ShowLegendProperty);
        set => SetValue(ShowLegendProperty, value);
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

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = BarHeight + (ShowLegend ? 20 : 0);
        var width = double.IsInfinity(availableSize.Width) ? 200 : availableSize.Width;
        return new Size(width, height);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        if (width <= 2)
        {
            return;
        }

        var barRect = new Rect(0, 0, width, BarHeight);
        var trackBrush = ResolveThemeBrush("ChartTrackBackgroundBrush", Brushes.DimGray);
        var radius = Math.Min(CornerRadius, BarHeight * 0.5);
        context.DrawRectangle(trackBrush, null, new RoundedRect(barRect, radius));

        var segments = Segments;
        if (segments is null || segments.Count == 0)
        {
            return;
        }

        double total = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            if (segments[i].Value > 0)
            {
                total += segments[i].Value;
            }
        }

        if (total > 0)
        {
            using (context.PushClip(new RoundedRect(barRect, radius)))
            {
                double x = 0;
                for (var i = 0; i < segments.Count; i++)
                {
                    var seg = segments[i];
                    if (seg.Value <= 0)
                    {
                        continue;
                    }

                    var segWidth = width * (seg.Value / total);
                    var brush = ResolveSegmentBrush(seg, i);
                    context.FillRectangle(brush, new Rect(x, 0, Math.Ceiling(segWidth), BarHeight));
                    x += segWidth;
                }
            }
        }

        if (ShowLegend)
        {
            DrawLegend(context, segments, total, width);
        }
    }

    void DrawLegend(DrawingContext context, IReadOnlyList<SegmentedBarSegment> segments, double total, double width)
    {
        var subtleBrush = ResolveThemeBrush("AppSubtleForegroundBrush", Brushes.Gray);
        var typeface = new Typeface("Inter", FontStyle.Normal, FontWeight.Normal);
        double x = 0;
        var y = BarHeight + 5;

        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            var brush = ResolveSegmentBrush(seg, i);
            var pct = total > 0 ? seg.Value / total * 100.0 : 0.0;
            var text = total > 0
                ? $"{seg.Label} ({pct.ToString("0.#", CultureInfo.InvariantCulture)}%)"
                : seg.Label;

            var formatted = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                11,
                subtleBrush);

            var itemWidth = 8 + 4 + formatted.Width + 12;
            if (x + itemWidth > width && x > 0)
            {
                break;
            }

            context.DrawEllipse(brush, null, new Point(x + 4, y + formatted.Height * 0.5), 3.5, 3.5);
            context.DrawText(formatted, new Point(x + 11, y));
            x += itemWidth;
        }
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }

    IBrush ResolveSegmentBrush(SegmentedBarSegment segment, int index)
    {
        if (segment.Brush is not null)
        {
            return segment.Brush;
        }

        var key = segment.ResourceKey ?? DefaultPaletteKeys[index % DefaultPaletteKeys.Length];
        return ResolveThemeBrush(key, Brushes.DodgerBlue);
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
