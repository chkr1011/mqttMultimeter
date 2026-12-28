using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.BrokerDashboard;

namespace mqttMultimeter.Tests.Pages.BrokerDashboard;

[TestClass]
public sealed class TrafficRateSpikeDetectorTests
{
    static IReadOnlyList<ChartDataPoint> BuildHistory(params double[] rates)
    {
        var start = DateTimeOffset.UtcNow.AddSeconds(-rates.Length);
        var points = new List<ChartDataPoint>(rates.Length);
        for (var i = 0; i < rates.Length; i++)
        {
            points.Add(new ChartDataPoint(start.AddSeconds(i), rates[i]));
        }

        return points;
    }

    [TestMethod]
    public void Evaluate_DuringColdStart_DoesNotFlagSpike()
    {
        var history = BuildHistory(1, 1, 1, 1);

        var result = TrafficRateSpikeDetector.Evaluate(100, history);

        Assert.IsFalse(result.IsSpike);
    }

    [TestMethod]
    public void Evaluate_BelowNoiseFloor_DoesNotFlagSpike()
    {
        var history = BuildHistory(0, 0, 0, 0, 0, 0);

        var result = TrafficRateSpikeDetector.Evaluate(5, history, minSpikeRate: 10.0);

        Assert.IsFalse(result.IsSpike);
    }

    [TestMethod]
    public void Evaluate_SteadyOrModerateIncrease_DoesNotFlagSpike()
    {
        var history = BuildHistory(10, 11, 9, 10, 10, 10);

        var result = TrafficRateSpikeDetector.Evaluate(25, history);

        Assert.IsFalse(result.IsSpike);
    }

    [TestMethod]
    public void Evaluate_SuddenSpikeAboveMultiplierAndSigma_FlagsSpikeWithBaselineStats()
    {
        var history = BuildHistory(10, 10, 10, 10, 10);

        var result = TrafficRateSpikeDetector.Evaluate(40, history);

        Assert.IsTrue(result.IsSpike);
        Assert.AreEqual(10.0, result.BaselineAverage, 0.001);
        Assert.AreEqual(4.0, result.Ratio, 0.001);
    }

    [TestMethod]
    public void Evaluate_BurstAfterSilenceAtOrAboveMinRate_FlagsSpike()
    {
        var history = BuildHistory(0, 0, 0, 0, 0);

        var result = TrafficRateSpikeDetector.Evaluate(12, history, minSpikeRate: 10.0);

        Assert.IsTrue(result.IsSpike);
        Assert.AreEqual(0.0, result.BaselineAverage, 0.001);
        Assert.AreEqual(0.0, result.Ratio, 0.001);
    }

    [TestMethod]
    public void Evaluate_HighVarianceHistory_RequiresBothMultiplierAndSigmaThresholds()
    {
        // Mean = 10, StdDev = 5 -> mean + 3*stdDev = 25, 3*mean = 30.
        var history = BuildHistory(5, 15, 5, 15, 5, 15);

        Assert.IsFalse(TrafficRateSpikeDetector.Evaluate(28, history).IsSpike);
        Assert.IsTrue(TrafficRateSpikeDetector.Evaluate(35, history).IsSpike);
    }
}
