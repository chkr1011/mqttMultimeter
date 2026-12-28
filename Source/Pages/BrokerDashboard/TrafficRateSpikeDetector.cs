using mqttMultimeter.Controls.Charts;

namespace mqttMultimeter.Pages.BrokerDashboard;

internal readonly record struct RateSpikeEvaluation(bool IsSpike, double BaselineAverage, double Ratio);

internal static class TrafficRateSpikeDetector
{
    public const int DefaultMinBaselineSamples = 5;
    public const int DefaultBaselineWindowSize = 30;
    public const double DefaultGlobalMinSpikeRate = 10.0;
    public const double DefaultTopicMinSpikeRate = 5.0;
    public const double DefaultMultiplierThreshold = 3.0;
    public const double DefaultSigmaThreshold = 3.0;

    public static RateSpikeEvaluation Evaluate(
        double currentRate,
        IReadOnlyList<ChartDataPoint> previousPoints,
        double minSpikeRate = DefaultGlobalMinSpikeRate,
        int minBaselineSamples = DefaultMinBaselineSamples,
        int baselineWindowSize = DefaultBaselineWindowSize,
        double multiplierThreshold = DefaultMultiplierThreshold,
        double sigmaThreshold = DefaultSigmaThreshold)
    {
        if (currentRate < minSpikeRate || previousPoints.Count < minBaselineSamples)
        {
            return new RateSpikeEvaluation(false, 0, 0);
        }

        var windowCount = Math.Min(previousPoints.Count, baselineWindowSize);
        var startIndex = previousPoints.Count - windowCount;

        double sum = 0;
        for (var i = startIndex; i < previousPoints.Count; i++)
        {
            sum += previousPoints[i].Value;
        }

        var mean = sum / windowCount;

        double sumSqDiff = 0;
        for (var i = startIndex; i < previousPoints.Count; i++)
        {
            var diff = previousPoints[i].Value - mean;
            sumSqDiff += diff * diff;
        }

        var stdDev = Math.Sqrt(sumSqDiff / windowCount);

        var exceedsMultiplier = mean <= double.Epsilon || currentRate >= mean * multiplierThreshold;
        var exceedsSigma = currentRate >= mean + stdDev * sigmaThreshold;
        var isSpike = exceedsMultiplier && exceedsSigma;

        var ratio = mean > double.Epsilon ? currentRate / mean : 0;
        return new RateSpikeEvaluation(isSpike, mean, ratio);
    }
}
