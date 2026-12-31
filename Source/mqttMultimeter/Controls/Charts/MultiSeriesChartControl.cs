using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using mqttMultimeter.Services.Charting;

namespace mqttMultimeter.Controls.Charts;

public sealed record ChartPointClickedEventArgs(string SeriesId, DateTimeOffset Timestamp, double Value);

/// <summary>
/// Interactive native Avalonia multi-series time-series chart supporting Dual Y-Axes (Left/Right),
/// normalized 0–100% scaling, Linear/Stepped/Smooth interpolation, LTTB downsampling,
/// mouse-wheel zoom &amp; drag pan, crosshair tooltips, click-to-inspect, and PNG export.
/// </summary>
public sealed class MultiSeriesChartControl : Control
{
    const double MinLeftMargin = 56;
    const double MaxLeftMargin = 96;
    const double MinRightMargin = 16;
    const double DualAxisRightMargin = 62;
    const double TopMargin = 16;
    const double BottomMargin = 28;
    const int GridLineCount = 4;

    public static readonly StyledProperty<IReadOnlyList<MultiSeriesChartSeriesData>?> SeriesProperty =
        AvaloniaProperty.Register<MultiSeriesChartControl, IReadOnlyList<MultiSeriesChartSeriesData>?>(nameof(Series));

    public static readonly StyledProperty<bool> UseNormalizedScalingProperty =
        AvaloniaProperty.Register<MultiSeriesChartControl, bool>(nameof(UseNormalizedScaling));

    public static readonly StyledProperty<TimeSpan?> RollingWindowProperty =
        AvaloniaProperty.Register<MultiSeriesChartControl, TimeSpan?>(nameof(RollingWindow));

    public static readonly StyledProperty<DateTimeOffset?> FrozenUntilProperty =
        AvaloniaProperty.Register<MultiSeriesChartControl, DateTimeOffset?>(nameof(FrozenUntil));

    public static readonly StyledProperty<DateTimeOffset?> SelectedTimestampProperty =
        AvaloniaProperty.Register<MultiSeriesChartControl, DateTimeOffset?>(nameof(SelectedTimestamp));

    public static readonly DirectProperty<MultiSeriesChartControl, bool> IsZoomedProperty =
        AvaloniaProperty.RegisterDirect<MultiSeriesChartControl, bool>(
            nameof(IsZoomed),
            o => o.IsZoomed);

    double? _hoverX;
    bool _isPanning;
    bool _panMoved;
    Point _panStartPoint;
    long _panStartMinTicks;
    long _panStartMaxTicks;
    double _panStartYZoomMin;
    double _panStartYZoomMax;

    // Optional zoomed viewport bounds (null = auto-scale to rolling window / data bounds).
    long? _zoomMinTicks;
    long? _zoomMaxTicks;
    double? _zoomYFractionMin; // 0..1 normalized Y viewport window (0=bottom, 1=top)
    double? _zoomYFractionMax;

    // Last rendered bounds and series screen points for zoom/pan and click hit-testing.
    Rect _lastPlotRect;
    long _lastMinTicks;
    long _lastMaxTicks;
    bool _isZoomed;
    readonly List<(MultiSeriesChartSeriesData Series, IReadOnlyList<ChartDataPoint> Sampled, Point[] ScreenPoints)> _lastRenderedSeries = [];

    public event Action<ChartPointClickedEventArgs>? PointClicked;

    static MultiSeriesChartControl()
    {
        AffectsRender<MultiSeriesChartControl>(
            SeriesProperty,
            UseNormalizedScalingProperty,
            RollingWindowProperty,
            FrozenUntilProperty,
            SelectedTimestampProperty);
    }

    public MultiSeriesChartControl()
    {
        ClipToBounds = true;
    }

    public IReadOnlyList<MultiSeriesChartSeriesData>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public bool UseNormalizedScaling
    {
        get => GetValue(UseNormalizedScalingProperty);
        set => SetValue(UseNormalizedScalingProperty, value);
    }

    public TimeSpan? RollingWindow
    {
        get => GetValue(RollingWindowProperty);
        set => SetValue(RollingWindowProperty, value);
    }

    public DateTimeOffset? FrozenUntil
    {
        get => GetValue(FrozenUntilProperty);
        set => SetValue(FrozenUntilProperty, value);
    }

    public DateTimeOffset? SelectedTimestamp
    {
        get => GetValue(SelectedTimestampProperty);
        set => SetValue(SelectedTimestampProperty, value);
    }

    public bool IsZoomed
    {
        get => _isZoomed;
        private set => SetAndRaise(IsZoomedProperty, ref _isZoomed, value);
    }

    public void ResetZoom()
    {
        _zoomMinTicks = null;
        _zoomMaxTicks = null;
        _zoomYFractionMin = null;
        _zoomYFractionMax = null;
        IsZoomed = false;
        InvalidateVisual();
    }

    public void RenderToPng(Stream outputStream, double scale = 2.0)
    {
        ArgumentNullException.ThrowIfNull(outputStream);

        var width = Math.Max(320, (int)Math.Round(Bounds.Width));
        var height = Math.Max(200, (int)Math.Round(Bounds.Height));
        var pixelSize = new PixelSize((int)Math.Round(width * scale), (int)Math.Round(height * scale));
        var dpi = new Vector(96 * scale, 96 * scale);

        using var bitmap = new RenderTargetBitmap(pixelSize, dpi);
        var bgBrush = ChartThemeHelper.ResolveBrush(this, "AppBackgroundBrush", Brushes.White);

        // Wrap in a temporary Border with solid theme background if rendering directly.
        var previousHover = _hoverX;
        _hoverX = null;
        try
        {
            using var ctx = bitmap.CreateDrawingContext();
            ctx.FillRectangle(bgBrush, new Rect(0, 0, width, height));
            RenderChart(ctx, new Size(width, height));
        }
        finally
        {
            _hoverX = previousHover;
        }

        bitmap.Save(outputStream, new PngBitmapEncoderOptions());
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

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);

        if (_isPanning && _lastPlotRect.Width > 1)
        {
            var dx = pos.X - _panStartPoint.X;
            var dy = pos.Y - _panStartPoint.Y;
            if (!_panMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
            {
                _panMoved = true;
            }

            if (!_panMoved)
            {
                return;
            }

            var tickSpan = _panStartMaxTicks - _panStartMinTicks;
            if (tickSpan > 0)
            {
                var tickShift = (long)Math.Round(-dx / _lastPlotRect.Width * tickSpan);
                _zoomMinTicks = _panStartMinTicks + tickShift;
                _zoomMaxTicks = _panStartMaxTicks + tickShift;
            }

            if (_zoomYFractionMin.HasValue && _zoomYFractionMax.HasValue && _lastPlotRect.Height > 1)
            {
                var ySpan = _panStartYZoomMax - _panStartYZoomMin;
                var yShift = dy / _lastPlotRect.Height * ySpan;
                _zoomYFractionMin = _panStartYZoomMin + yShift;
                _zoomYFractionMax = _panStartYZoomMax + yShift;
            }

            IsZoomed = true;
            InvalidateVisual();
            return;
        }

        _hoverX = pos.X;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (!_isPanning)
        {
            _hoverX = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.ClickCount >= 2)
        {
            ResetZoom();
            e.Handled = true;
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsLeftButtonPressed && _lastPlotRect.Contains(point.Position) && _lastMaxTicks > _lastMinTicks)
        {
            _isPanning = true;
            _panMoved = false;
            _panStartPoint = point.Position;
            _panStartMinTicks = _zoomMinTicks ?? _lastMinTicks;
            _panStartMaxTicks = _zoomMaxTicks ?? _lastMaxTicks;
            _panStartYZoomMin = _zoomYFractionMin ?? 0.0;
            _panStartYZoomMax = _zoomYFractionMax ?? 1.0;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isPanning)
        {
            var wasClick = !_panMoved;
            var releasePos = e.GetPosition(this);
            _isPanning = false;
            _panMoved = false;
            e.Pointer.Capture(null);
            e.Handled = true;

            if (wasClick)
            {
                TryRaisePointClicked(releasePos);
            }
        }
    }

    void TryRaisePointClicked(Point clickPos)
    {
        if (PointClicked is null || _lastRenderedSeries.Count == 0 || !_lastPlotRect.Contains(clickPos))
        {
            return;
        }

        ChartPointClickedEventArgs? best = null;
        var bestDistSq = double.MaxValue;

        foreach (var (series, sampled, screenPoints) in _lastRenderedSeries)
        {
            if (screenPoints.Length == 0)
            {
                continue;
            }

            var nearestIdx = ChartGeometryBuilder.FindNearestIndex(screenPoints, clickPos.X);
            var sp = screenPoints[nearestIdx];
            var dx = sp.X - clickPos.X;
            var dy = sp.Y - clickPos.Y;
            var distSq = dx * dx + dy * dy;

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                var pt = sampled[nearestIdx];
                best = new ChartPointClickedEventArgs(series.Id, pt.Timestamp, pt.Value);
            }
        }

        if (best is not null)
        {
            PointClicked.Invoke(best);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (_lastPlotRect.Width <= 1 || _lastMaxTicks <= _lastMinTicks)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var factor = e.Delta.Y > 0 ? 0.8 : 1.25;

        // X-axis zoom centered at cursor X.
        var curMin = _zoomMinTicks ?? _lastMinTicks;
        var curMax = _zoomMaxTicks ?? _lastMaxTicks;
        var curSpan = curMax - curMin;
        if (curSpan > 0)
        {
            var tRatio = Math.Clamp((pos.X - _lastPlotRect.Left) / _lastPlotRect.Width, 0.0, 1.0);
            var anchor = curMin + (long)Math.Round(curSpan * tRatio);
            var newSpan = Math.Clamp((long)Math.Round(curSpan * factor), TimeSpan.TicksPerSecond, TimeSpan.TicksPerDay * 7);
            _zoomMinTicks = anchor - (long)Math.Round(newSpan * tRatio);
            _zoomMaxTicks = _zoomMinTicks + newSpan;
        }

        // Ctrl+Wheel also zooms Y-axis vertically around cursor Y.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && _lastPlotRect.Height > 1)
        {
            var yMin = _zoomYFractionMin ?? 0.0;
            var yMax = _zoomYFractionMax ?? 1.0;
            var ySpan = yMax - yMin;
            var yRatio = 1.0 - Math.Clamp((pos.Y - _lastPlotRect.Top) / _lastPlotRect.Height, 0.0, 1.0);
            var yAnchor = yMin + ySpan * yRatio;
            var newYSpan = Math.Clamp(ySpan * factor, 0.05, 5.0);
            _zoomYFractionMin = yAnchor - newYSpan * yRatio;
            _zoomYFractionMax = _zoomYFractionMin + newYSpan;
        }

        IsZoomed = true;
        InvalidateVisual();
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        RenderChart(context, Bounds.Size);
    }

    void RenderChart(DrawingContext context, Size size)
    {
        var width = size.Width;
        var height = size.Height;
        if (width < 80 || height < 60)
        {
            return;
        }

        var subtleBrush = ChartThemeHelper.ResolveBrush(this, "AppSubtleForegroundBrush", Brushes.Gray);
        var gridBrush = ChartThemeHelper.ResolveBrush(this, "ChartGridLineBrush", Brushes.DarkGray);
        var hoverBrush = ChartThemeHelper.ResolveBrush(this, "ChartHoverLineBrush", Brushes.Gray);
        var tooltipBg = ChartThemeHelper.ResolveBrush(this, "ChartTooltipBackgroundBrush", Brushes.Black);
        var tooltipBorder = ChartThemeHelper.ResolveBrush(this, "ChartTooltipBorderBrush", Brushes.Gray);
        var tooltipFg = ChartThemeHelper.ResolveBrush(this, "ChartTooltipForegroundBrush", Brushes.White);

        var allSeries = Series;
        if (allSeries is null || allSeries.Count == 0)
        {
            DrawCenteredHint(context, size, "Add a topic or JSON field to start live plotting", subtleBrush);
            return;
        }

        // Determine time range.
        var hasAnyPoints = false;
        var dataMinTicks = long.MaxValue;
        var dataMaxTicks = long.MinValue;

        foreach (var s in allSeries)
        {
            if (s.Points.Count == 0)
            {
                continue;
            }

            hasAnyPoints = true;
            var first = s.Points[0].Timestamp.Ticks;
            var last = s.Points[^1].Timestamp.Ticks;
            if (first < dataMinTicks)
            {
                dataMinTicks = first;
            }

            if (last > dataMaxTicks)
            {
                dataMaxTicks = last;
            }
        }

        if (!hasAnyPoints)
        {
            DrawCenteredHint(context, size, "Waiting for incoming numeric or state payloads…", subtleBrush);
            return;
        }

        long minTicks;
        long maxTicks;

        if (_zoomMinTicks.HasValue && _zoomMaxTicks.HasValue && _zoomMaxTicks.Value > _zoomMinTicks.Value)
        {
            minTicks = _zoomMinTicks.Value;
            maxTicks = _zoomMaxTicks.Value;
        }
        else if (RollingWindow is { } window && window > TimeSpan.Zero)
        {
            // Anchor on FrozenUntil or the latest recorded data point so hovering an idle chart
            // never causes points to suddenly jump or scroll off-screen.
            var anchorEnd = FrozenUntil?.Ticks ?? dataMaxTicks;
            maxTicks = anchorEnd;
            minTicks = anchorEnd - window.Ticks;
        }
        else
        {
            minTicks = dataMinTicks;
            maxTicks = dataMaxTicks;
            if (maxTicks <= minTicks)
            {
                minTicks -= TimeSpan.TicksPerSecond;
                maxTicks += TimeSpan.TicksPerSecond;
            }
        }

        _lastMinTicks = minTicks;
        _lastMaxTicks = maxTicks;

        // Filter each series to the visible time window (with 1 point margin on each side for clean clipping).
        var normalized = UseNormalizedScaling;
        var hasRightAxis = !normalized && allSeries.Any(s => s.Axis == ChartYAxis.Right && s.Points.Count > 0);
        var hasLeftAxis = normalized || allSeries.Any(s => s.Axis == ChartYAxis.Left && s.Points.Count > 0) || !hasRightAxis;

        var rightMargin = hasRightAxis ? DualAxisRightMargin : MinRightMargin;
        var leftMargin = hasLeftAxis ? MinLeftMargin : 16;

        // Compute Y ranges for Left and Right axes from visible points.
        var (leftMin, leftMax) = ComputeAxisRange(allSeries, ChartYAxis.Left, minTicks, maxTicks, normalized);
        var (rightMin, rightMax) = hasRightAxis
            ? ComputeAxisRange(allSeries, ChartYAxis.Right, minTicks, maxTicks, normalized: false)
            : (0.0, 1.0);

        // Apply optional vertical Y-zoom window.
        if (_zoomYFractionMin.HasValue && _zoomYFractionMax.HasValue)
        {
            (leftMin, leftMax) = ApplyYZoom(leftMin, leftMax, _zoomYFractionMin.Value, _zoomYFractionMax.Value);
            if (hasRightAxis)
            {
                (rightMin, rightMax) = ApplyYZoom(rightMin, rightMax, _zoomYFractionMin.Value, _zoomYFractionMax.Value);
            }
        }

        // Measure left Y-axis label widths so labels never clip.
        if (hasLeftAxis)
        {
            var maxLabelW = 0.0;
            for (var i = 0; i <= GridLineCount; i++)
            {
                var v = leftMin + (leftMax - leftMin) * (i / (double)GridLineCount);
                var label = normalized ? $"{v:0}%" : ChartGeometryBuilder.FormatCompactAxisValue(v);
                var ft = CreateText(label, 10, subtleBrush);
                if (ft.Width > maxLabelW)
                {
                    maxLabelW = ft.Width;
                }
            }

            leftMargin = Math.Clamp(Math.Ceiling(maxLabelW) + 14, MinLeftMargin, MaxLeftMargin);
        }

        var plotWidth = width - leftMargin - rightMargin;
        var plotHeight = height - TopMargin - BottomMargin;
        if (plotWidth < 20 || plotHeight < 20)
        {
            return;
        }

        var plotRect = new Rect(leftMargin, TopMargin, plotWidth, plotHeight);
        _lastPlotRect = plotRect;

        // Draw horizontal gridlines and Y-axis tick labels.
        var gridPen = new Pen(gridBrush, 1, ChartThemeHelper.Dash3x3);
        for (var i = 0; i <= GridLineCount; i++)
        {
            var frac = i / (double)GridLineCount;
            var y = plotRect.Bottom - frac * plotRect.Height;
            context.DrawLine(gridPen, new Point(plotRect.Left, y), new Point(plotRect.Right, y));

            if (hasLeftAxis)
            {
                var val = leftMin + (leftMax - leftMin) * frac;
                var label = normalized ? $"{val:0}%" : ChartGeometryBuilder.FormatCompactAxisValue(val);
                var ft = CreateText(label, 10, subtleBrush);
                context.DrawText(ft, new Point(Math.Max(2, plotRect.Left - ft.Width - 6), y - ft.Height / 2));
            }

            if (hasRightAxis)
            {
                var val = rightMin + (rightMax - rightMin) * frac;
                var label = ChartGeometryBuilder.FormatCompactAxisValue(val);
                var ft = CreateText(label, 10, subtleBrush);
                context.DrawText(ft, new Point(plotRect.Right + 6, y - ft.Height / 2));
            }
        }

        // Draw axis border lines.
        var axisPen = new Pen(gridBrush, 1);
        context.DrawLine(axisPen, new Point(plotRect.Left, plotRect.Top), new Point(plotRect.Left, plotRect.Bottom));
        context.DrawLine(axisPen, new Point(plotRect.Left, plotRect.Bottom), new Point(plotRect.Right, plotRect.Bottom));
        if (hasRightAxis)
        {
            context.DrawLine(axisPen, new Point(plotRect.Right, plotRect.Top), new Point(plotRect.Right, plotRect.Bottom));
        }

        // Draw X-axis timestamps (5 ticks).
        const int xTickCount = 4;
        var spanTicks = (double)(maxTicks - minTicks);
        var timeFormat = spanTicks > TimeSpan.TicksPerHour * 12 ? "MM-dd HH:mm" : "HH:mm:ss";
        for (var i = 0; i <= xTickCount; i++)
        {
            var frac = i / (double)xTickCount;
            var tickVal = minTicks + (long)Math.Round(spanTicks * frac);
            var ts = new DateTimeOffset(Math.Clamp(tickVal, DateTimeOffset.MinValue.Ticks, DateTimeOffset.MaxValue.Ticks), TimeSpan.Zero).ToLocalTime();
            var label = ts.ToString(timeFormat, CultureInfo.InvariantCulture);
            var ft = CreateText(label, 10, subtleBrush);
            var x = plotRect.Left + frac * plotRect.Width - ft.Width / 2;
            x = Math.Clamp(x, plotRect.Left, Math.Max(plotRect.Left, plotRect.Right - ft.Width));
            context.DrawText(ft, new Point(x, plotRect.Bottom + 6));
        }

        // Render each visible series inside clipped plot rect, collecting hover hits.
        var maxDownsamplePoints = Math.Max(240, (int)(plotWidth * 2));
        var hoverHits = new List<(MultiSeriesChartSeriesData Series, ChartDataPoint Point, Point ScreenPos)>();
        var hasHover = _hoverX.HasValue && _hoverX.Value >= plotRect.Left && _hoverX.Value <= plotRect.Right;
        _lastRenderedSeries.Clear();

        using (context.PushClip(plotRect))
        {
            foreach (var series in allSeries)
            {
                var visiblePoints = SliceVisiblePoints(series.Points, minTicks, maxTicks);
                if (visiblePoints.Count == 0)
                {
                    continue;
                }

                var sampled = visiblePoints.Count > maxDownsamplePoints
                    ? LttbDownsampler.Downsample(visiblePoints, maxDownsamplePoints)
                    : visiblePoints;

                double yMin;
                double yMax;
                if (normalized)
                {
                    var (sMin, sMax) = ComputeSeriesMinMax(sampled);
                    yMin = sMin;
                    yMax = sMax;
                }
                else if (series.Axis == ChartYAxis.Right && hasRightAxis)
                {
                    yMin = rightMin;
                    yMax = rightMax;
                }
                else
                {
                    yMin = leftMin;
                    yMax = leftMax;
                }

                var yRange = yMax - yMin;
                if (yRange <= 0)
                {
                    yRange = 1.0;
                }

                var screenPoints = new Point[sampled.Count];
                for (var i = 0; i < sampled.Count; i++)
                {
                    var pt = sampled[i];
                    var xFrac = (pt.Timestamp.Ticks - minTicks) / spanTicks;
                    var yFrac = (pt.Value - yMin) / yRange;
                    if (normalized && _zoomYFractionMin.HasValue && _zoomYFractionMax.HasValue)
                    {
                        var zSpan = Math.Max(1e-6, _zoomYFractionMax.Value - _zoomYFractionMin.Value);
                        yFrac = (yFrac - _zoomYFractionMin.Value) / zSpan;
                    }

                    var sx = plotRect.Left + xFrac * plotRect.Width;
                    var sy = plotRect.Bottom - yFrac * plotRect.Height;
                    screenPoints[i] = new Point(sx, sy);
                }

                _lastRenderedSeries.Add((series, sampled, screenPoints));

                var brush = new SolidColorBrush(series.Color);
                var pen = new Pen(brush, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

                if (screenPoints.Length == 1)
                {
                    context.DrawEllipse(brush, null, screenPoints[0], 3.5, 3.5);
                }
                else
                {
                    var geometry = BuildCurveGeometry(screenPoints, series.Interpolation);
                    context.DrawGeometry(null, pen, geometry);

                    if (screenPoints.Length <= 40)
                    {
                        for (var i = 0; i < screenPoints.Length; i++)
                        {
                            context.DrawEllipse(brush, null, screenPoints[i], 2.5, 2.5);
                        }
                    }
                }

                if (hasHover)
                {
                    var nearestIdx = ChartGeometryBuilder.FindNearestIndex(screenPoints, _hoverX!.Value);
                    hoverHits.Add((series, sampled[nearestIdx], screenPoints[nearestIdx]));
                }
            }
        }

        // Draw selected message marker (vertical accent line + point rings) when synchronized with Message History.
        if (SelectedTimestamp is { } selTs)
        {
            var selTicks = selTs.UtcTicks;
            if (selTicks >= minTicks && selTicks <= maxTicks && spanTicks > 0)
            {
                var selX = plotRect.Left + (selTicks - minTicks) / spanTicks * plotRect.Width;
                var accentBrush = ChartThemeHelper.ResolveBrush(this, "AppSidebarSelectedIconBrush", Brushes.DodgerBlue);
                var selectionPen = new Pen(accentBrush, 1.5);
                context.DrawLine(selectionPen, new Point(selX, plotRect.Top), new Point(selX, plotRect.Bottom));

                foreach (var (series, sampled, screenPoints) in _lastRenderedSeries)
                {
                    if (sampled.Count == 0)
                    {
                        continue;
                    }

                    var nearestIdx = ChartGeometryBuilder.FindNearestIndex(screenPoints, selX);
                    var deltaTicks = Math.Abs(sampled[nearestIdx].Timestamp.UtcTicks - selTicks);
                    if (deltaTicks <= TimeSpan.TicksPerMillisecond * 250 && plotRect.Contains(screenPoints[nearestIdx]))
                    {
                        var sp = screenPoints[nearestIdx];
                        var seriesBrush = new SolidColorBrush(series.Color);
                        context.DrawEllipse(tooltipBg, new Pen(seriesBrush, 2.2), sp, 6.0, 6.0);
                        context.DrawEllipse(seriesBrush, null, sp, 3.0, 3.0);
                    }
                }
            }
        }

        // Draw crosshair & multi-series tooltip.
        if (hasHover && hoverHits.Count > 0)
        {
            var hoverX = _hoverX!.Value;
            var crosshairPen = new Pen(hoverBrush, 1, ChartThemeHelper.Dash3x2);
            context.DrawLine(crosshairPen, new Point(hoverX, plotRect.Top), new Point(hoverX, plotRect.Bottom));

            foreach (var hit in hoverHits)
            {
                if (plotRect.Contains(hit.ScreenPos))
                {
                    var fill = new SolidColorBrush(hit.Series.Color);
                    context.DrawEllipse(fill, new Pen(tooltipBg, 1.5), hit.ScreenPos, 4.2, 4.2);
                }
            }

            DrawMultiSeriesTooltip(context, plotRect, hoverX, hoverHits, tooltipBg, tooltipBorder, tooltipFg, subtleBrush);
        }
    }

    static StreamGeometry BuildCurveGeometry(Point[] pts, ChartInterpolationMode mode)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(pts[0], isFilled: false);

        switch (mode)
        {
            case ChartInterpolationMode.Stepped:
                for (var i = 1; i < pts.Length; i++)
                {
                    ctx.LineTo(new Point(pts[i].X, pts[i - 1].Y));
                    ctx.LineTo(pts[i]);
                }

                break;

            case ChartInterpolationMode.Smooth when pts.Length >= 3:
                for (var i = 0; i < pts.Length - 1; i++)
                {
                    var p0 = i > 0 ? pts[i - 1] : pts[i];
                    var p1 = pts[i];
                    var p2 = pts[i + 1];
                    var p3 = i + 2 < pts.Length ? pts[i + 2] : pts[i + 1];

                    var cp1X = p1.X + (p2.X - p0.X) / 6.0;
                    var cp1Y = p1.Y + (p2.Y - p0.Y) / 6.0;
                    var cp2X = p2.X - (p3.X - p1.X) / 6.0;
                    var cp2Y = p2.Y - (p3.Y - p1.Y) / 6.0;

                    // Clamp control point Y to segment min/max to prevent overshoot on plateaus.
                    var segMinY = Math.Min(p1.Y, p2.Y);
                    var segMaxY = Math.Max(p1.Y, p2.Y);
                    cp1Y = Math.Clamp(cp1Y, segMinY, segMaxY);
                    cp2Y = Math.Clamp(cp2Y, segMinY, segMaxY);

                    ctx.CubicBezierTo(new Point(cp1X, cp1Y), new Point(cp2X, cp2Y), p2);
                }

                break;

            default:
                for (var i = 1; i < pts.Length; i++)
                {
                    ctx.LineTo(pts[i]);
                }

                break;
        }

        ctx.EndFigure(isClosed: false);
        return geometry;
    }

    static void DrawMultiSeriesTooltip(
        DrawingContext context,
        Rect plotRect,
        double hoverX,
        List<(MultiSeriesChartSeriesData Series, ChartDataPoint Point, Point ScreenPos)> hits,
        IBrush bg,
        IBrush border,
        IBrush fg,
        IBrush subtle)
    {
        var primaryTime = hits[0].Point.Timestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var headerText = CreateText(primaryTime, 10.5, subtle, isMedium: true);

        var rowTexts = new List<(Color Color, FormattedText Label, FormattedText Value)>(hits.Count);
        var maxLabelW = 0.0;
        var maxValW = 0.0;

        foreach (var hit in hits)
        {
            var labelStr = hit.Series.Label.Length > 28 ? hit.Series.Label[..27] + "…" : hit.Series.Label;
            var valStr = hit.Series.ValueFormatter is not null
                ? hit.Series.ValueFormatter(hit.Point.Value)
                : ChartGeometryBuilder.FormatCompactAxisValue(hit.Point.Value);

            var lFt = CreateText(labelStr, 11, fg);
            var vFt = CreateText(valStr, 11, fg, isMedium: true);
            if (lFt.Width > maxLabelW)
            {
                maxLabelW = lFt.Width;
            }

            if (vFt.Width > maxValW)
            {
                maxValW = vFt.Width;
            }

            rowTexts.Add((hit.Series.Color, lFt, vFt));
        }

        const double padX = 10;
        const double padY = 7;
        const double swatchSize = 8;
        const double rowHeight = 16;

        var boxWidth = Math.Max(headerText.Width + padX * 2, padX * 2 + swatchSize + 6 + maxLabelW + 14 + maxValW);
        var boxHeight = padY * 2 + headerText.Height + 4 + rowTexts.Count * rowHeight;

        var boxX = hoverX + 12 + boxWidth <= plotRect.Right
            ? hoverX + 12
            : Math.Max(plotRect.Left + 4, hoverX - boxWidth - 12);
        var boxY = plotRect.Top + 8;

        var rect = new Rect(boxX, boxY, boxWidth, boxHeight);
        context.DrawRectangle(bg, new Pen(border, 1), rect, 6, 6);
        context.DrawText(headerText, new Point(boxX + padX, boxY + padY));

        var y = boxY + padY + headerText.Height + 4;
        foreach (var (color, lFt, vFt) in rowTexts)
        {
            context.DrawRectangle(new SolidColorBrush(color), null, new Rect(boxX + padX, y + (rowHeight - swatchSize) / 2, swatchSize, swatchSize), 2, 2);
            context.DrawText(lFt, new Point(boxX + padX + swatchSize + 6, y + (rowHeight - lFt.Height) / 2));
            context.DrawText(vFt, new Point(boxX + boxWidth - padX - vFt.Width, y + (rowHeight - vFt.Height) / 2));
            y += rowHeight;
        }
    }

    static IReadOnlyList<ChartDataPoint> SliceVisiblePoints(
        IReadOnlyList<ChartDataPoint> points,
        long minTicks,
        long maxTicks)
    {
        if (points.Count == 0)
        {
            return [];
        }

        var first = 0;
        while (first < points.Count && points[first].Timestamp.Ticks < minTicks)
        {
            first++;
        }

        if (first > 0)
        {
            first--;
        }

        var last = points.Count - 1;
        while (last >= first && points[last].Timestamp.Ticks > maxTicks)
        {
            last--;
        }

        if (last < points.Count - 1)
        {
            last++;
        }

        if (first > last)
        {
            return [];
        }

        var count = last - first + 1;
        if (first == 0 && count == points.Count)
        {
            return points;
        }

        var slice = new ChartDataPoint[count];
        for (var i = 0; i < count; i++)
        {
            slice[i] = points[first + i];
        }

        return slice;
    }

    static (double Min, double Max) ComputeAxisRange(
        IReadOnlyList<MultiSeriesChartSeriesData> allSeries,
        ChartYAxis axis,
        long minTicks,
        long maxTicks,
        bool normalized)
    {
        if (normalized)
        {
            return (0.0, 100.0);
        }

        var min = double.MaxValue;
        var max = double.MinValue;

        foreach (var s in allSeries)
        {
            if (s.Axis != axis)
            {
                continue;
            }

            foreach (var pt in SliceVisiblePoints(s.Points, minTicks, maxTicks))
            {
                if (pt.Value < min)
                {
                    min = pt.Value;
                }

                if (pt.Value > max)
                {
                    max = pt.Value;
                }
            }
        }

        if (min == double.MaxValue || max == double.MinValue)
        {
            return (0.0, 1.0);
        }

        return PadRange(min, max);
    }

    static (double Min, double Max) ComputeSeriesMinMax(IReadOnlyList<ChartDataPoint> points)
    {
        var min = double.MaxValue;
        var max = double.MinValue;
        for (var i = 0; i < points.Count; i++)
        {
            var v = points[i].Value;
            if (v < min)
            {
                min = v;
            }

            if (v > max)
            {
                max = v;
            }
        }

        return PadRange(min, max);
    }

    static (double Min, double Max) PadRange(double min, double max)
    {
        var span = max - min;
        if (span < 1e-9)
        {
            var pad = Math.Abs(min) > 1e-9 ? Math.Abs(min) * 0.1 : 1.0;
            return (min - pad, max + pad);
        }

        var margin = span * 0.08;
        return (min - margin, max + margin);
    }

    static (double Min, double Max) ApplyYZoom(double min, double max, double fracMin, double fracMax)
    {
        var span = max - min;
        return (min + span * fracMin, min + span * fracMax);
    }

    static void DrawCenteredHint(DrawingContext context, Size size, string text, IBrush brush)
    {
        var ft = CreateText(text, 12.5, brush);
        context.DrawText(ft, new Point((size.Width - ft.Width) / 2, (size.Height - ft.Height) / 2));
    }

    static FormattedText CreateText(string text, double fontSize, IBrush brush, bool isMedium = false) =>
        new(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            isMedium ? ChartThemeHelper.MediumTypeface : ChartThemeHelper.NormalTypeface,
            fontSize,
            brush);
}
