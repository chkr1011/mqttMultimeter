using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Main;

namespace mqttMultimeter.Tests.Main;

[TestClass]
public sealed class SplashWindowTests
{
    [TestMethod]
    public void FormatVersionText_PrefixesPlainVersionWithV()
    {
        Assert.AreEqual("v2026.12.25", SplashWindow.FormatVersionText("2026.12.25"));
    }

    [TestMethod]
    public void FormatVersionText_DoesNotDuplicateLeadingV()
    {
        Assert.AreEqual("v1.2.3", SplashWindow.FormatVersionText("v1.2.3"));
        Assert.AreEqual("V1.2.3", SplashWindow.FormatVersionText("V1.2.3"));
    }

    [TestMethod]
    public void FormatVersionText_TrimsWhitespace()
    {
        Assert.AreEqual("v0.0.0", SplashWindow.FormatVersionText("  0.0.0  "));
    }

    [TestMethod]
    public void FormatVersionText_ReturnsEmptyForNullOrWhitespace()
    {
        Assert.AreEqual(string.Empty, SplashWindow.FormatVersionText(null));
        Assert.AreEqual(string.Empty, SplashWindow.FormatVersionText("   "));
    }

    [TestMethod]
    public void CalculateRemainingSplashDelay_ReturnsRemainingTimeWhenUnderMinimum()
    {
        var remaining = SplashWindow.CalculateRemainingDelay(
            TimeSpan.FromMilliseconds(250),
            TimeSpan.FromMilliseconds(600));

        Assert.AreEqual(TimeSpan.FromMilliseconds(350), remaining);
    }

    [TestMethod]
    public void CalculateRemainingSplashDelay_ReturnsZeroWhenMinimumReachedOrExceeded()
    {
        Assert.AreEqual(
            TimeSpan.Zero,
            SplashWindow.CalculateRemainingDelay(TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(600)));

        Assert.AreEqual(
            TimeSpan.Zero,
            SplashWindow.CalculateRemainingDelay(TimeSpan.FromMilliseconds(950), TimeSpan.FromMilliseconds(600)));
    }
}
