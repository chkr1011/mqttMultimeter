namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Immutable point-in-time snapshot extracted from a <see cref="TimeSeriesRingBuffer"/>.
/// </summary>
public sealed class TimeSeriesSnapshot
{
    public TimeSeriesSnapshot(
        IReadOnlyList<ChartDataPoint> points,
        double min,
        double max,
        double average,
        double p95,
        double latest,
        long version)
    {
        Points = points ?? throw new ArgumentNullException(nameof(points));
        Min = min;
        Max = max;
        Average = average;
        P95 = p95;
        Latest = latest;
        Version = version;
    }

    public static readonly TimeSeriesSnapshot Empty = new([], 0, 0, 0, 0, 0, 0);

    public IReadOnlyList<ChartDataPoint> Points { get; }

    public int Count => Points.Count;

    public bool HasData => Points.Count > 0;

    public double Min { get; }

    public double Max { get; }

    public double Average { get; }

    public double P95 { get; }

    public double Latest { get; }

    public long Version { get; }
}

/// <summary>
/// Thread-safe, fixed-capacity ring buffer for live numeric time-series data.
/// Keeps memory usage strictly bounded regardless of session duration.
/// </summary>
public sealed class TimeSeriesRingBuffer
{
    readonly Lock _gate = new();
    readonly ChartDataPoint[] _buffer;

    int _head;
    int _count;
    long _version;

    public TimeSeriesRingBuffer(int capacity = 120)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        }

        Capacity = capacity;
        _buffer = new ChartDataPoint[capacity];
    }

    public int Capacity { get; }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    public void Add(double value, DateTimeOffset? timestamp = null)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return;
        }

        var sample = new ChartDataPoint(timestamp ?? DateTimeOffset.UtcNow, value);

        lock (_gate)
        {
            _buffer[_head] = sample;
            _head = (_head + 1) % Capacity;
            if (_count < Capacity)
            {
                _count++;
            }

            _version++;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                return;
            }

            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
            _version++;
        }
    }

    public IReadOnlyList<ChartDataPoint> GetPoints()
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                return [];
            }

            var points = new ChartDataPoint[_count];
            var startIndex = _count == Capacity ? _head : 0;

            for (var i = 0; i < _count; i++)
            {
                points[i] = _buffer[(startIndex + i) % Capacity];
            }

            return points;
        }
    }

    public TimeSeriesSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                return new TimeSeriesSnapshot([], 0, 0, 0, 0, 0, _version);
            }

            var points = new ChartDataPoint[_count];
            var sortedValues = new double[_count];
            var startIndex = _count == Capacity ? _head : 0;

            var min = double.MaxValue;
            var max = double.MinValue;
            double sum = 0;

            for (var i = 0; i < _count; i++)
            {
                var point = _buffer[(startIndex + i) % Capacity];
                points[i] = point;
                sortedValues[i] = point.Value;

                if (point.Value < min)
                {
                    min = point.Value;
                }

                if (point.Value > max)
                {
                    max = point.Value;
                }

                sum += point.Value;
            }

            Array.Sort(sortedValues);
            var p95 = ComputePercentileSorted(sortedValues, 0.95);

            return new TimeSeriesSnapshot(
                points,
                min,
                max,
                sum / _count,
                p95,
                points[^1].Value,
                _version);
        }
    }

    public static double ComputePercentileSorted(double[] sortedValues, double percentile)
    {
        ArgumentNullException.ThrowIfNull(sortedValues);
        if (sortedValues.Length == 0)
        {
            return 0;
        }

        if (sortedValues.Length == 1)
        {
            return sortedValues[0];
        }

        var clamped = Math.Clamp(percentile, 0.0, 1.0);
        var position = clamped * (sortedValues.Length - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        if (lower == upper)
        {
            return sortedValues[lower];
        }

        var fraction = position - lower;
        return sortedValues[lower] + (sortedValues[upper] - sortedValues[lower]) * fraction;
    }

    /// <summary>
    /// Downsamples a time series using the Largest-Triangle-Three-Buckets (LTTB) algorithm
    /// to preserve visual peaks and valleys when rendering more samples than available pixels.
    /// </summary>
    public static IReadOnlyList<ChartDataPoint> DownsampleLttb(IReadOnlyList<ChartDataPoint> points, int maxPoints)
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
