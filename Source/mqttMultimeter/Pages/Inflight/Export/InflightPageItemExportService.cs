using System.Text;
using mqttMultimeter.Pages.Inflight.Export.Model;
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
            export.Messages.Add(InflightPageExportMessage.FromApplicationMessage(item.Message, item.Timestamp, item.Direction));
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
        if (export?.Messages is null)
        {
            return;
        }

        var messages = new List<InflightPageImportedMessage>(export.Messages.Count);
        foreach (var message in export.Messages)
        {
            var timestamp = message.Timestamp is { } value && value != default
                ? value
                : DateTime.Now;

            messages.Add(new InflightPageImportedMessage(message.ToApplicationMessage(), timestamp, message.Direction));
        }

        inflightPage.ImportMessages(messages);
    }
}
