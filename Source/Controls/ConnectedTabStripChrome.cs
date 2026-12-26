using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace mqttMultimeter.Controls;

/// <summary>
/// Renders a Chrome/WinUI-style connected folder-tab strip background and single-path
/// active tab contour (with outward concave bottom fillets and no bottom border under
/// the active tab), snapped to physical device pixels for crisp lines at any DPI scale.
/// </summary>
public sealed class ConnectedTabStripChrome : Control
{
    const double TopCornerRadiusDip = 8.0;
    const double BottomFilletRadiusDip = 6.0;
    const double InactiveSeparatorHeightDip = 16.0;

    public static readonly StyledProperty<IBrush?> StripBackgroundProperty =
        AvaloniaProperty.Register<ConnectedTabStripChrome, IBrush?>(nameof(StripBackground));

    public static readonly StyledProperty<IBrush?> ActiveTabBackgroundProperty =
        AvaloniaProperty.Register<ConnectedTabStripChrome, IBrush?>(nameof(ActiveTabBackground));

    public static readonly StyledProperty<IBrush?> StrokeBrushProperty =
        AvaloniaProperty.Register<ConnectedTabStripChrome, IBrush?>(nameof(StrokeBrush));

    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<ConnectedTabStripChrome, CornerRadius>(nameof(CornerRadius), new CornerRadius(6, 6, 0, 0));

    TabControl? _tabControl;
    RenderSnapshot _lastSnapshot;

    static ConnectedTabStripChrome()
    {
        AffectsRender<ConnectedTabStripChrome>(
            StripBackgroundProperty,
            ActiveTabBackgroundProperty,
            StrokeBrushProperty,
            CornerRadiusProperty);
    }

    public ConnectedTabStripChrome()
    {
        IsHitTestVisible = false;
    }

    public IBrush? StripBackground
    {
        get => GetValue(StripBackgroundProperty);
        set => SetValue(StripBackgroundProperty, value);
    }

    public IBrush? ActiveTabBackground
    {
        get => GetValue(ActiveTabBackgroundProperty);
        set => SetValue(ActiveTabBackgroundProperty, value);
    }

    public IBrush? StrokeBrush
    {
        get => GetValue(StrokeBrushProperty);
        set => SetValue(StrokeBrushProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _tabControl = this.FindAncestorOfType<TabControl>();
        if (_tabControl is not null)
        {
            _tabControl.SelectionChanged += OnTabSelectionChanged;
        }

        LayoutUpdated += OnLayoutUpdated;
        ActualThemeVariantChanged += OnThemeVariantChanged;
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_tabControl is not null)
        {
            _tabControl.SelectionChanged -= OnTabSelectionChanged;
            _tabControl = null;
        }

        LayoutUpdated -= OnLayoutUpdated;
        ActualThemeVariantChanged -= OnThemeVariantChanged;

        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        if (scale <= 0)
        {
            scale = 1.0;
        }

        var strokePx = Math.Max(1.0, Math.Round(1.0 * scale));
        var strokeThickness = strokePx / scale;
        var halfStroke = strokeThickness * 0.5;

        double SnapEdge(double dip) => Math.Round(dip * scale) / scale;

        var w = SnapEdge(width);
        var h = SnapEdge(height);

        // 1. Draw recessed tab-strip background with top corner radius.
        if (StripBackground is { } stripBrush)
        {
            var stripRect = new Rect(0, 0, w, h);
            if (CornerRadius == default)
            {
                context.FillRectangle(stripBrush, stripRect);
            }
            else
            {
                var rounded = new RoundedRect(stripRect, CornerRadius);
                context.DrawRectangle(stripBrush, null, rounded);
            }
        }

        var tabs = CollectVisibleTabs();
        Rect? activeRect = null;
        var selectedIndex = -1;

        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            if (tab.IsSelected)
            {
                selectedIndex = i;
                var topLeft = tab.TranslatePoint(default, this);
                if (topLeft.HasValue && tab.Bounds.Width > 0 && tab.Bounds.Height > 0)
                {
                    activeRect = new Rect(topLeft.Value, tab.Bounds.Size);
                }

                break;
            }
        }

        // 2. Draw subtle 1px vertical dividers after inactive tabs (except directly adjacent to the selected tab).
        if (StrokeBrush is { } separatorBrush && tabs.Count > 1)
        {
            var sepPen = new Pen(separatorBrush, strokeThickness);
            for (var i = 0; i < tabs.Count; i++)
            {
                if (i == selectedIndex || i + 1 == selectedIndex)
                {
                    continue;
                }

                var tab = tabs[i];
                if (tab.IsPointerOver || (i + 1 < tabs.Count && tabs[i + 1].IsPointerOver))
                {
                    continue;
                }

                var origin = tab.TranslatePoint(default, this);
                if (!origin.HasValue)
                {
                    continue;
                }

                var sepX = SnapEdge(origin.Value.X + tab.Bounds.Width) + halfStroke;
                var centerY = origin.Value.Y + (tab.Bounds.Height * 0.5);
                var sepY0 = SnapEdge(centerY - (InactiveSeparatorHeightDip * 0.5));
                var sepY1 = SnapEdge(centerY + (InactiveSeparatorHeightDip * 0.5));
                context.DrawLine(sepPen, new Point(sepX, sepY0), new Point(sepX, sepY1));
            }
        }

        var yBase = h - halfStroke;

        // If no active tab is measurable yet, draw the full baseline and return.
        if (!activeRect.HasValue)
        {
            if (StrokeBrush is { } fallbackStroke)
            {
                context.DrawLine(new Pen(fallbackStroke, strokeThickness), new Point(0, yBase), new Point(w, yBase));
            }

            return;
        }

        var rect = activeRect.Value;
        var x0 = SnapEdge(rect.Left) + halfStroke;
        var x1 = SnapEdge(rect.Right) - halfStroke;
        var y0 = SnapEdge(rect.Top) + halfStroke;

        var tabWidth = Math.Max(4.0, x1 - x0);
        var tabHeight = Math.Max(4.0, yBase - y0);

        var rTop = Math.Min(TopCornerRadiusDip, Math.Min(tabWidth * 0.5, tabHeight * 0.5));
        var rLeftBottom = Math.Min(BottomFilletRadiusDip, Math.Min(Math.Max(0.0, x0), tabHeight - rTop));
        var rRightBottom = Math.Min(BottomFilletRadiusDip, Math.Min(Math.Max(0.0, w - x1), tabHeight - rTop));

        // 3. Fill the active tab body (extending cleanly down to `h` so zero strip background or line remains underneath).
        if (ActiveTabBackground is { } activeFill)
        {
            var fillGeometry = BuildActiveTabFillGeometry(x0, x1, y0, yBase, h, rTop, rLeftBottom, rRightBottom);
            context.DrawGeometry(activeFill, null, fillGeometry);
        }

        // 4. Draw the single continuous 1px contour: left baseline -> outward curve -> active tab top -> outward curve -> right baseline.
        if (StrokeBrush is { } borderBrush)
        {
            var contourGeometry = BuildContinuousContourGeometry(w, x0, x1, y0, yBase, rTop, rLeftBottom, rRightBottom);
            var pen = new Pen(borderBrush, strokeThickness, lineCap: PenLineCap.Flat, lineJoin: PenLineJoin.Round);
            context.DrawGeometry(null, pen, contourGeometry);
        }
    }

    static StreamGeometry BuildActiveTabFillGeometry(
        double x0,
        double x1,
        double y0,
        double yBase,
        double bottomEdge,
        double rTop,
        double rLeftBottom,
        double rRightBottom)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();

        var leftFlareX = x0 - rLeftBottom;
        var rightFlareX = x1 + rRightBottom;

        ctx.BeginFigure(new Point(leftFlareX, bottomEdge), isFilled: true);
        ctx.LineTo(new Point(leftFlareX, yBase));

        if (rLeftBottom > 0.1)
        {
            ctx.ArcTo(
                new Point(x0, yBase - rLeftBottom),
                new Size(rLeftBottom, rLeftBottom),
                0,
                isLargeArc: false,
                SweepDirection.CounterClockwise);
        }
        else
        {
            ctx.LineTo(new Point(x0, yBase));
        }

        ctx.LineTo(new Point(x0, y0 + rTop));
        if (rTop > 0.1)
        {
            ctx.ArcTo(
                new Point(x0 + rTop, y0),
                new Size(rTop, rTop),
                0,
                isLargeArc: false,
                SweepDirection.Clockwise);
        }

        ctx.LineTo(new Point(x1 - rTop, y0));
        if (rTop > 0.1)
        {
            ctx.ArcTo(
                new Point(x1, y0 + rTop),
                new Size(rTop, rTop),
                0,
                isLargeArc: false,
                SweepDirection.Clockwise);
        }

        ctx.LineTo(new Point(x1, yBase - rRightBottom));
        if (rRightBottom > 0.1)
        {
            ctx.ArcTo(
                new Point(rightFlareX, yBase),
                new Size(rRightBottom, rRightBottom),
                0,
                isLargeArc: false,
                SweepDirection.CounterClockwise);
        }
        else
        {
            ctx.LineTo(new Point(x1, yBase));
        }

        ctx.LineTo(new Point(rightFlareX, bottomEdge));
        ctx.EndFigure(isClosed: true);

        return geometry;
    }

    static StreamGeometry BuildContinuousContourGeometry(
        double stripWidth,
        double x0,
        double x1,
        double y0,
        double yBase,
        double rTop,
        double rLeftBottom,
        double rRightBottom)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();

        var leftFlareX = x0 - rLeftBottom;
        var rightFlareX = x1 + rRightBottom;

        ctx.BeginFigure(new Point(0, yBase), isFilled: false);
        ctx.LineTo(new Point(leftFlareX, yBase));

        if (rLeftBottom > 0.1)
        {
            ctx.ArcTo(
                new Point(x0, yBase - rLeftBottom),
                new Size(rLeftBottom, rLeftBottom),
                0,
                isLargeArc: false,
                SweepDirection.CounterClockwise);
        }

        ctx.LineTo(new Point(x0, y0 + rTop));
        if (rTop > 0.1)
        {
            ctx.ArcTo(
                new Point(x0 + rTop, y0),
                new Size(rTop, rTop),
                0,
                isLargeArc: false,
                SweepDirection.Clockwise);
        }

        ctx.LineTo(new Point(x1 - rTop, y0));
        if (rTop > 0.1)
        {
            ctx.ArcTo(
                new Point(x1, y0 + rTop),
                new Size(rTop, rTop),
                0,
                isLargeArc: false,
                SweepDirection.Clockwise);
        }

        ctx.LineTo(new Point(x1, yBase - rRightBottom));
        if (rRightBottom > 0.1)
        {
            ctx.ArcTo(
                new Point(rightFlareX, yBase),
                new Size(rRightBottom, rRightBottom),
                0,
                isLargeArc: false,
                SweepDirection.CounterClockwise);
        }

        ctx.LineTo(new Point(stripWidth, yBase));
        ctx.EndFigure(isClosed: false);

        return geometry;
    }

    List<TabItem> CollectVisibleTabs()
    {
        var list = new List<TabItem>();
        if (_tabControl is null)
        {
            return list;
        }

        foreach (var child in _tabControl.GetVisualDescendants())
        {
            if (child is TabItem tabItem &&
                tabItem.IsVisible &&
                ReferenceEquals(tabItem.FindAncestorOfType<TabControl>(), _tabControl))
            {
                list.Add(tabItem);
            }
        }

        return list;
    }

    void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        InvalidateVisual();
    }

    void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }

    void OnLayoutUpdated(object? sender, EventArgs e)
    {
        var snapshot = CaptureSnapshot();
        if (!snapshot.Equals(_lastSnapshot))
        {
            _lastSnapshot = snapshot;
            InvalidateVisual();
        }
    }

    RenderSnapshot CaptureSnapshot()
    {
        var tabs = CollectVisibleTabs();
        var selectedIdx = -1;
        var hoveredMask = 0;
        Rect selectedBounds = default;

        for (var i = 0; i < tabs.Count; i++)
        {
            var t = tabs[i];
            if (t.IsPointerOver && i < 31)
            {
                hoveredMask |= 1 << i;
            }

            if (t.IsSelected)
            {
                selectedIdx = i;
                var pt = t.TranslatePoint(default, this);
                if (pt.HasValue)
                {
                    selectedBounds = new Rect(pt.Value, t.Bounds.Size);
                }
            }
        }

        return new RenderSnapshot(Bounds.Size, tabs.Count, selectedIdx, hoveredMask, selectedBounds);
    }

    readonly record struct RenderSnapshot(
        Size StripSize,
        int TabCount,
        int SelectedIndex,
        int HoveredMask,
        Rect SelectedBounds);
}
