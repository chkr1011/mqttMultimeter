using System.Collections.Generic;
using System.Globalization;
using System.IO;
using mqttMultimeter.Common;

namespace mqttMultimeter.Logging;

/// <summary>
/// The text of an exported log, meant to be attached to a bug report. It never has the settings.
/// </summary>
public static class LogReport
{
    /// <param name="clientEntries">The MQTT client log, or null to leave it out.</param>
    public static string Create(AppVersions versions, IEnumerable<ApplicationLogEntry> entries, IEnumerable<ApplicationLogEntry>? clientEntries)
    {
        var report = new StringWriter(CultureInfo.InvariantCulture);

        report.WriteLine($"mqttMultimeter {versions.App}");
        report.WriteLine($".NET {versions.DotNet}");
        report.WriteLine($"Avalonia {versions.Avalonia}");
        report.WriteLine($"MQTTnet {versions.MqttNet}");
        report.WriteLine(versions.OperatingSystem);
        report.WriteLine();
        report.WriteLine("Error texts of libraries may contain host names or file paths.");

        WriteSection(report, "Application log", entries);

        if (clientEntries != null)
        {
            WriteSection(report, "MQTT client log (contains topics and client data)", clientEntries);
        }

        return report.ToString();
    }

    static void WriteSection(TextWriter report, string title, IEnumerable<ApplicationLogEntry> entries)
    {
        report.WriteLine();
        report.WriteLine(title);
        report.WriteLine();

        foreach (var entry in entries)
        {
            report.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{entry.Level}] {entry.Source}: {entry.Message}"));

            if (entry.Exception != null)
            {
                report.WriteLine(entry.Exception);
            }
        }
    }
}
