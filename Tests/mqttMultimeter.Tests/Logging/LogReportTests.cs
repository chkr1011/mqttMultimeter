using System;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Common;
using mqttMultimeter.Logging;

namespace mqttMultimeter.Tests.Logging;

[TestClass]
public sealed class LogReportTests
{
    static readonly AppVersions Versions = new("2026.12.3", new Version(10, 0, 1), new Version(11, 3, 2), new Version(5, 1, 0, 7), "Test OS 6.1");

    static readonly ApplicationLogEntry ApplicationEntry = new(new DateTimeOffset(2026, 12, 22, 14, 3, 12, 45, TimeSpan.FromHours(-5)),
        LogLevel.Warning,
        "Test.Source",
        "Something happened",
        "System.InvalidOperationException: Broken");

    static readonly ApplicationLogEntry ClientEntry = new(new DateTimeOffset(2026, 12, 22, 14, 3, 13, TimeSpan.FromHours(-5)),
        LogLevel.Trace,
        "MqttClient",
        "TX >>> Publish: [Topic=secret/topic]",
        null);

    [TestMethod]
    public void The_report_leaves_out_the_client_entries_unless_asked()
    {
        var report = LogReport.Create(Versions, [ApplicationEntry], null);

        Assert.Contains("Something happened", report);
        Assert.DoesNotContain("secret/topic", report);
        Assert.DoesNotContain("MQTT client log", report);

        report = LogReport.Create(Versions, [ApplicationEntry], [ClientEntry]);

        Assert.Contains("Something happened", report);
        Assert.Contains("2026-12-22 14:03:13.000 -05:00 [Trace] MqttClient: TX >>> Publish: [Topic=secret/topic]", report);
    }

    [TestMethod]
    public void The_report_has_the_versions_first_and_full_dates_with_the_offset()
    {
        var report = LogReport.Create(Versions, [ApplicationEntry], null);

        string[] parts =
        [
            "2026.12.3",
            "10.0.1",
            "11.3.2",
            "5.1.0.7",
            "Test OS 6.1",
            "2026-12-22 14:03:12.045 -05:00 [Warning] Test.Source: Something happened",
            "System.InvalidOperationException: Broken"
        ];

        var position = 0;
        foreach (var part in parts)
        {
            position = report.IndexOf(part, position, StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, position, $"'{part}' is missing or out of order in:{Environment.NewLine}{report}");
        }

        // Library errors may name hosts and files, which the user should know before sharing.
        Assert.Contains("host names or file paths", report);
    }
}
