using Avalonia;
using Avalonia.Media;

namespace mqttMultimeter.Controls;

internal static class ConnectedTabStripGeometryBuilder
{
    public static StreamGeometry BuildActiveTabFillGeometry(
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

    public static StreamGeometry BuildContinuousContourGeometry(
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
}
