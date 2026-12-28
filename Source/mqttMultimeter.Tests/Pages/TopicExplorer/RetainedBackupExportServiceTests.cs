using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;
using Newtonsoft.Json;

namespace mqttMultimeter.Tests.Pages.TopicExplorer;

[TestClass]
public sealed class RetainedBackupExportServiceTests
{
    [TestMethod]
    public async Task ExportAsync_WritesInflightCompatibleJsonBackup()
    {
        using var tempDir = new TemporaryDirectory();
        var filePath = Path.Combine(tempDir.Path, "backup.mqtt_inflight");
        var timestamp = new DateTime(2026, 5, 10, 14, 30, 0, DateTimeKind.Utc);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic("devices/sensor1/state")
            .WithPayload("online")
            .WithRetainFlag(true)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

        await RetainedBackupExportService.ExportAsync([(message, timestamp)], filePath);

        Assert.IsTrue(File.Exists(filePath));
        var json = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
        var export = JsonConvert.DeserializeObject<InflightPageExport>(json);

        Assert.IsNotNull(export);
        Assert.IsNotNull(export.Messages);
        Assert.HasCount(1, export.Messages);
        Assert.AreEqual("devices/sensor1/state", export.Messages[0].Topic);
        Assert.IsTrue(export.Messages[0].Retain);
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, export.Messages[0].QualityOfServiceLevel);
        Assert.IsNotNull(export.Messages[0].Payload);
        Assert.AreEqual("online", Encoding.UTF8.GetString(export.Messages[0].Payload!));
    }

    [TestMethod]
    public void CreateSuggestedFileName_SanitizesTopicBranch()
    {
        var fileName = RetainedBackupExportService.CreateSuggestedFileName("home/sensors/#");

        Assert.IsTrue(fileName.StartsWith("retained-backup-home_sensors_#-", StringComparison.Ordinal)
            || fileName.StartsWith("retained-backup-home_sensors_", StringComparison.Ordinal));
        Assert.IsTrue(fileName.EndsWith(".mqtt_inflight", StringComparison.Ordinal));
        Assert.DoesNotContain("/", fileName);
    }
}
