using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class MetricNumberFormatterTests
{
    [TestMethod]
    [DataRow(42d, "42")]
    [DataRow(1234d, "1,234")]
    [DataRow(15400d, "15.4k")]
    [DataRow(2500000d, "2.5M")]
    [DataRow(3250000000d, "3.25G")]
    public void FormatNumber_AbbreviatesLargeMagnitudes(double value, string expected)
    {
        Assert.AreEqual(expected, MetricNumberFormatter.FormatNumber(value));
    }

    [TestMethod]
    public void FormatCompactCount_FormatsCounts()
    {
        Assert.AreEqual("999", MetricNumberFormatter.FormatCompactCount(999));
        Assert.AreEqual("1.5k", MetricNumberFormatter.FormatCompactCount(1500));
        Assert.AreEqual("2.4M", MetricNumberFormatter.FormatCompactCount(2_400_000));
    }

    [TestMethod]
    public void FormatDurationAndSeconds_FormatsHumanReadableIntervals()
    {
        Assert.AreEqual("0 s", MetricNumberFormatter.FormatSecondsWithDuration(0));
        Assert.AreEqual("45 s", MetricNumberFormatter.FormatSecondsWithDuration(45));
        Assert.AreEqual("125 s (2m 5s)", MetricNumberFormatter.FormatSecondsWithDuration(125));
        Assert.AreEqual("1d 2h 3m", MetricNumberFormatter.FormatDuration(86400 + 7200 + 180));
    }
}
