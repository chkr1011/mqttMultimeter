using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Pages.Inflight.Export.Model;
using MQTTnet;
using Newtonsoft.Json;

namespace mqttMultimeter.Pages.Inflight.Export;

public sealed class InflightPageItemExportService
{
    public async Task Export(InflightPageViewModel inflightPage, string fileName)
    {
        ArgumentNullException.ThrowIfNull(inflightPage);

        ArgumentNullException.ThrowIfNull(fileName);

        var export = new InflightPageExport
        {
            Messages = new List<InflightPageExportMessage>(inflightPage.Items.Count)
        };

        foreach (var item in inflightPage.Items)
        {
            export.Messages.Add(CreateMessageModel(item));
        }

        var json = JsonConvert.SerializeObject(export, Formatting.Indented);

        await File.WriteAllTextAsync(fileName, json, Encoding.UTF8, CancellationToken.None);
    }

    public async Task Import(InflightPageViewModel inflightPage, string fileName)
    {
        ArgumentNullException.ThrowIfNull(inflightPage);

        ArgumentNullException.ThrowIfNull(fileName);

        var json = await File.ReadAllTextAsync(fileName, Encoding.UTF8, CancellationToken.None);
        var export = JsonConvert.DeserializeObject<InflightPageExport>(json);

        if (export == null)
        {
            return;
        }

        if (export.Messages == null)
        {
            return;
        }

        var messages = new List<InflightPageImportedMessage>(export.Messages.Count);
        foreach (var message in export.Messages)
        {
            // Legacy export files do not contain a timestamp (or may contain a default value).
            // Normalize to the current time here so downstream view models always receive a valid timestamp.
            var timestamp = message.Timestamp is { } value && value != default
                ? value
                : DateTime.Now;

            messages.Add(new InflightPageImportedMessage(CreateMessage(message), timestamp));
        }

        inflightPage.ImportMessages(messages);
    }

    static MqttApplicationMessage CreateMessage(InflightPageExportMessage model)
    {
        var message = new MqttApplicationMessage
        {
            Topic = model.Topic,
            ResponseTopic = model.ResponseTopic,
            QualityOfServiceLevel = model.QualityOfServiceLevel,
            Retain = model.Retain,
            Dup = model.Dup,
            ContentType = model.ContentType,
            CorrelationData = model.CorrelationData,
            SubscriptionIdentifiers = model.SubscriptionIdentifiers,
            TopicAlias = model.TopicAlias,
            MessageExpiryInterval = model.MessageExpiryInterval,
            PayloadFormatIndicator = model.PayloadFormatIndicator,
            UserProperties = model.UserProperties,
            PayloadSegment = new ArraySegment<byte>(model.Payload ?? Array.Empty<byte>())
        };

        return message;
    }

    static InflightPageExportMessage CreateMessageModel(InflightPageItemViewModel item)
    {
        var message = item.Message;
        var exportMessage = new InflightPageExportMessage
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
            Timestamp = item.Timestamp,
            Payload = null // Will be set later!
        };

        if (message.Payload.Length > 0)
        {
            exportMessage.Payload = message.Payload.ToArray();
        }
        else
        {
            exportMessage.Payload = [];
        }

        return exportMessage;
    }
}