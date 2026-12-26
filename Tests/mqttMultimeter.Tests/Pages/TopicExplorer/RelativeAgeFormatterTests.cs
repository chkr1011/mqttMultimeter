using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TopicExplorer;

namespace mqttMultimeter.Tests.Pages.TopicExplorer;

[TestClass]
public sealed class RelativeAgeFormatterTests
{
    [TestMethod]
    public void Format_HandlesNullAndAgeBuckets()
    {
        var now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.AreEqual(string.Empty, RelativeAgeFormatter.Format(null, now));
        Assert.AreEqual("just now", RelativeAgeFormatter.Format(now.AddSeconds(2), now));
        Assert.AreEqual("just now", RelativeAgeFormatter.Format(now.AddSeconds(-3), now));
        Assert.AreEqual("12s ago", RelativeAgeFormatter.Format(now.AddSeconds(-12), now));
        Assert.AreEqual("7m ago", RelativeAgeFormatter.Format(now.AddMinutes(-7), now));
        Assert.AreEqual("3h ago", RelativeAgeFormatter.Format(now.AddHours(-3), now));
        Assert.AreEqual("5d ago", RelativeAgeFormatter.Format(now.AddDays(-5), now));
    }
}
