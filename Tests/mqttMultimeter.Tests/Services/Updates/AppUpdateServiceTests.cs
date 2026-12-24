using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates;

namespace mqttMultimeter.Tests.Services.Updates;

[TestClass]
public sealed class AppUpdateServiceTests
{
    [TestMethod]
    public void CurrentVersionDisplay_DoesNotContainSourceRevisionMetadata()
    {
        var service = new AppUpdateService(new JsonSerializerService());

        Assert.IsFalse(string.IsNullOrWhiteSpace(service.CurrentVersionDisplay));
        Assert.DoesNotContain('+', service.CurrentVersionDisplay);
    }

    [TestMethod]
    [DataRow("2026.03.1", "2026.3.0.0", true)]
    [DataRow("2026.03.0", "2026.3.0.0", false)]
    [DataRow("2026.03.0", "2026.3.0", false)]
    [DataRow("2026.12.0", "1.10.0.318", true)]
    [DataRow("2027.01.0", "2026.12.5.0", true)]
    [DataRow("2026.12.0", "2027.1.0.0", false)]
    public void IsNewerVersion_HandlesCalendarAndLegacyVersions(string latestText, string currentText, bool expected)
    {
        var latest = Version.Parse(latestText);
        var current = Version.Parse(currentText);

        Assert.AreEqual(expected, AppUpdateService.IsNewerVersion(latest, current));
    }
}
