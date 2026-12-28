using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Inflight.Export;

[TestClass]
public sealed class InflightPageItemExportServiceTests
{
    static InflightPageViewModel CreatePage(InflightPageItemExportService exportService)
    {
        return new InflightPageViewModel(
            new FakeMqttClientService(),
            exportService,
            NullLogger<InflightPageViewModel>.Instance);
    }

    [TestMethod]
    public async Task ExportAndImport_PreservesMessagePropertiesPayloadAndTimestamp()
    {
        using var tempDir = new TemporaryDirectory();
        var filePath = tempDir.GetFilePath("messages.mqtt_inflight");
        var exportService = new InflightPageItemExportService();

        var sourcePage = CreatePage(exportService);
        var timestamp = new DateTime(2026, 6, 15, 14, 30, 0, DateTimeKind.Local);
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("plant/boiler/temp")
            .WithPayload(Encoding.UTF8.GetBytes("98.6"))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag()
            .WithContentType("text/plain")
            .Build();

        sourcePage.ImportMessages([new InflightPageImportedMessage(message, timestamp, InflightMessageDirection.Published)]);
        await Eventually.WaitUntilAsync(() => sourcePage.Items.Count == 1, timeoutMs: 2500);
        await exportService.Export(sourcePage, filePath);

        var targetPage = CreatePage(exportService);
        await exportService.Import(targetPage, filePath);
        await Eventually.WaitUntilAsync(() => targetPage.Items.Count == 1, timeoutMs: 2500);

        Assert.HasCount(1, targetPage.Items);
        var imported = targetPage.Items[0];
        Assert.AreEqual("plant/boiler/temp", imported.Topic);
        Assert.AreEqual("98.6", Encoding.UTF8.GetString(imported.Payload));
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, imported.QualityOfServiceLevel);
        Assert.IsTrue(imported.Retain);
        Assert.AreEqual("text/plain", imported.ContentType);
        Assert.AreEqual(timestamp, imported.Timestamp);
        Assert.AreEqual(InflightMessageDirection.Published, imported.Direction);
    }

    [TestMethod]
    public async Task Import_NormalizesMissingTimestampInLegacyExport()
    {
        using var tempDir = new TemporaryDirectory();
        var filePath = tempDir.GetFilePath("legacy.mqtt_inflight");
        await File.WriteAllTextAsync(filePath, """
            {
              "Messages": [
                {
                  "Topic": "legacy/topic",
                  "Payload": "aGVsbG8="
                }
              ]
            }
            """);

        var exportService = new InflightPageItemExportService();
        var targetPage = CreatePage(exportService);

        await exportService.Import(targetPage, filePath);
        await Eventually.WaitUntilAsync(() => targetPage.Items.Count == 1, timeoutMs: 2500);

        Assert.HasCount(1, targetPage.Items);
        var imported = targetPage.Items[0];
        Assert.AreEqual("legacy/topic", imported.Topic);
        Assert.AreNotEqual(default, imported.Timestamp);
    }
}
