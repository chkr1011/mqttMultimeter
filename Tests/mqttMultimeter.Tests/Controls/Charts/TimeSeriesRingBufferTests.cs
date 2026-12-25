using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls.Charts;

namespace mqttMultimeter.Tests.Controls.Charts;

[TestClass]
public sealed class TimeSeriesRingBufferTests
{
    [TestMethod]
    public void Add_RespectsCapacityAndPreservesChronologicalOrder()
    {
        var buffer = new TimeSeriesRingBuffer(capacity: 3);
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        buffer.Add(10, t0);
        buffer.Add(20, t0.AddSeconds(1));
        buffer.Add(30, t0.AddSeconds(2));
        buffer.Add(40, t0.AddSeconds(3));

        var snapshot = buffer.GetSnapshot();

        Assert.AreEqual(3, snapshot.Count);
        Assert.AreEqual(20, snapshot.Points[0].Value);
        Assert.AreEqual(30, snapshot.Points[1].Value);
        Assert.AreEqual(40, snapshot.Points[2].Value);
        Assert.AreEqual(20, snapshot.Min);
        Assert.AreEqual(40, snapshot.Max);
        Assert.AreEqual(30, snapshot.Average, 0.0001);
        Assert.AreEqual(39, snapshot.P95, 0.0001);
        Assert.AreEqual(40, snapshot.Latest);
        Assert.AreEqual(4, snapshot.Version);
    }

    [TestMethod]
    public void Add_IgnoresNaNAndInfinity()
    {
        var buffer = new TimeSeriesRingBuffer(capacity: 5);

        buffer.Add(double.NaN);
        buffer.Add(double.PositiveInfinity);
        buffer.Add(double.NegativeInfinity);
        buffer.Add(42);

        var snapshot = buffer.GetSnapshot();

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(42, snapshot.Latest);
    }

    [TestMethod]
    public void Clear_EmptiesBufferAndIncrementsVersion()
    {
        var buffer = new TimeSeriesRingBuffer(capacity: 5);
        buffer.Add(5);
        var versionBefore = buffer.Version;

        buffer.Clear();
        var snapshot = buffer.GetSnapshot();

        Assert.AreEqual(0, snapshot.Count);
        Assert.IsFalse(snapshot.HasData);
        Assert.IsGreaterThan(versionBefore, snapshot.Version);
    }

    [TestMethod]
    public void DownsampleLttb_PreservesEndpointsAndProminentPeak()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var points = new List<ChartDataPoint>(100);
        for (var i = 0; i < 100; i++)
        {
            var value = i == 50 ? 1000.0 : 10.0;
            points.Add(new ChartDataPoint(t0.AddSeconds(i), value));
        }

        var downsampled = TimeSeriesRingBuffer.DownsampleLttb(points, maxPoints: 10);

        Assert.HasCount(10, downsampled);
        Assert.AreEqual(points[0], downsampled[0]);
        Assert.AreEqual(points[^1], downsampled[^1]);
        Assert.IsTrue(ContainsValue(downsampled, 1000.0), "Expected LTTB downsampling to preserve the prominent spike.");
    }

    static bool ContainsValue(IReadOnlyList<ChartDataPoint> points, double target)
    {
        foreach (var p in points)
        {
            if (Math.Abs(p.Value - target) < 0.0001)
            {
                return true;
            }
        }

        return false;
    }
}
