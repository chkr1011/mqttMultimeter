using System.Buffers;
using System.Text;
using mqttMultimeter.Pages.Inflight.Export.Model;
using MQTTnet;
using Newtonsoft.Json;

namespace mqttMultimeter.Pages.TopicExplorer;

public static class RetainedBackupExportService
{
    public static async Task ExportAsync(
        IReadOnlyList<(MqttApplicationMessage Message, DateTime Timestamp)> items,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var export = new InflightPageExport
        {
            Messages = new List<InflightPageExportMessage>(items.Count)
        };

        foreach (var (message, timestamp) in items)
        {
            export.Messages.Add(new InflightPageExportMessage
            {
                Topic = message.Topic,
                ResponseTopic = message.ResponseTopic,
                QualityOfServiceLevel = message.QualityOfServiceLevel,
                Retain = message.Retain,
                Dup = message.Dup,
                ContentType = message.ContentType,
                CorrelationData = message.CorrelationData,
                SubscriptionIdentifiers = message.SubscriptionIdentifiers,
                TopicAlias = message.TopicAlias,
                MessageExpiryInterval = message.MessageExpiryInterval,
                PayloadFormatIndicator = message.PayloadFormatIndicator,
                UserProperties = message.UserProperties,
                Timestamp = timestamp,
                Payload = message.Payload.Length > 0 ? message.Payload.ToArray() : []
            });
        }

        var json = JsonConvert.SerializeObject(export, Formatting.Indented);
        await File.WriteAllTextAsync(filePath, json, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    }

    public static string CreateSuggestedFileName(string? branchPath)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        if (string.IsNullOrWhiteSpace(branchPath))
        {
            return $"retained-backup-{stamp}.mqtt_inflight";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(branchPath.Length);
        foreach (var ch in branchPath.Trim())
        {
            builder.Append(ch == '/' || Array.IndexOf(invalidChars, ch) >= 0 ? '_' : ch);
        }

        var sanitized = builder.ToString().Trim('_', '.', ' ');
        return string.IsNullOrEmpty(sanitized)
            ? $"retained-backup-{stamp}.mqtt_inflight"
            : $"retained-backup-{sanitized}-{stamp}.mqtt_inflight";
    }
}
