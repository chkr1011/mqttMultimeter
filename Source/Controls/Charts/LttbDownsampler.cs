namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Downsamples time-series points using the Largest-Triangle-Three-Buckets (LTTB) algorithm
/// to preserve visual peaks and valleys when rendering more samples than available pixels.
/// </summary>
public static class LttbDownsampler
{
    public static IReadOnlyList<ChartDataPoint> Downsample(IReadOnlyList<ChartDataPoint> points, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (maxPoints < 2 || points.Count <= maxPoints)
        {
            return points;
        }

        if (maxPoints == 2)
        {
            return [points[0], points[^1]];
        }

        var sampled = new ChartDataPoint[maxPoints];
        var bucketSize = (double)(points.Count - 2) / (maxPoints - 2);

        sampled[0] = points[0];
        var previousSelectedIndex = 0;

        for (var bucket = 0; bucket < maxPoints - 2; bucket++)
        {
            var avgRangeStart = (int)Math.Floor((bucket + 1) * bucketSize) + 1;
            var avgRangeEnd = (int)Math.Floor((bucket + 2) * bucketSize) + 1;
            avgRangeEnd = Math.Min(avgRangeEnd, points.Count);

            var avgRangeLength = Math.Max(1, avgRangeEnd - avgRangeStart);
            double avgX = 0;
            double avgY = 0;
            for (var i = avgRangeStart; i < avgRangeEnd; i++)
            {
                avgX += i;
                avgY += points[i].Value;
            }

            avgX /= avgRangeLength;
            avgY /= avgRangeLength;

            var rangeOffs = (int)Math.Floor(bucket * bucketSize) + 1;
            var rangeTo = (int)Math.Floor((bucket + 1) * bucketSize) + 1;
            rangeTo = Math.Min(rangeTo, points.Count - 1);

            var pointAX = (double)previousSelectedIndex;
            var pointAY = points[previousSelectedIndex].Value;

            var maxArea = -1.0;
            var maxAreaIndex = rangeOffs;

            for (var i = rangeOffs; i < rangeTo; i++)
            {
                var area = Math.Abs(
                    (pointAX - avgX) * (points[i].Value - pointAY) -
                    (pointAX - i) * (avgY - pointAY)) * 0.5;

                if (area > maxArea)
                {
                    maxArea = area;
                    maxAreaIndex = i;
                }
            }

            sampled[bucket + 1] = points[maxAreaIndex];
            previousSelectedIndex = maxAreaIndex;
        }

        sampled[maxPoints - 1] = points[^1];
        return sampled;
    }
}
