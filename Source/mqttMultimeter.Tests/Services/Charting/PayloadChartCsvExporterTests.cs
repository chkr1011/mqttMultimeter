using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Services.Charting;

namespace mqttMultimeter.Tests.Services.Charting;

[TestClass]
public sealed class PayloadChartCsvExporterTests
{
    [TestMethod]
    public void ExportToString_MergesTimestampsAndFormatsValues()
    {
        var t1 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddSeconds(5);

        var s1 = new CsvExportSeries("Temp, C", [new ChartDataPoint(t1, 21.5), new ChartDataPoint(t2, 22.0)]);
        var s2 = new CsvExportSeries("Relay", [new ChartDataPoint(t2, 1.0)], v => v > 0.5 ? "ON" : "OFF");

        var csv = PayloadChartCsvExporter.ExportToString([s1, s2]);
        var lines = csv.Trim().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

        Assert.AreEqual(3, lines.Length);
        Assert.AreEqual("Timestamp,\"Temp, C\",Relay", lines[0]);
        Assert.AreEqual("2026-12-29T10:00:00.000Z,21.5,", lines[1]);
        Assert.AreEqual("2026-12-29T10:00:05.000Z,22,ON", lines[2]);
    }
}
