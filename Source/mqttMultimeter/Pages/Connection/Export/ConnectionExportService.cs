using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;

namespace mqttMultimeter.Pages.Connection.Export;

public sealed class ConnectionExportService(JsonSerializerService jsonSerializerService)
{
    readonly JsonSerializerService _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));

    public static string CreateSuggestedFileName(string? connectionName)
    {
        if (string.IsNullOrWhiteSpace(connectionName))
        {
            return "connection.json";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(connectionName.Length);

        foreach (var ch in connectionName.Trim())
        {
            builder.Append(Array.IndexOf(invalidChars, ch) >= 0 ? '_' : ch);
        }

        var sanitized = builder.ToString().Trim('.', ' ');
        return string.IsNullOrEmpty(sanitized) ? "connection.json" : $"{sanitized}.json";
    }

    public Task ExportAsync(ConnectionItemViewModel item, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        return ExportAsync([item], stream, cancellationToken);
    }

    public async Task ExportAsync(IEnumerable<ConnectionItemViewModel> items, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(stream);

        // Passwords and authentication data are intentionally excluded from exported files.
        var state = ConnectionPageStateFactory.Create(items, includeSecrets: false);
        var json = _jsonSerializerService.SerializeToString(state);

        if (stream.CanSeek)
        {
            stream.SetLength(0);
        }

        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
        await writer.WriteAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConnectionPageState> ImportAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var json = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("The selected file is empty.");
        }

        JsonNode? rootNode;
        try
        {
            rootNode = JsonNode.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The selected file does not contain valid JSON.", exception);
        }

        if (rootNode is JsonArray)
        {
            var connections = _jsonSerializerService.Deserialize<List<ConnectionState>>(json);
            return new ConnectionPageState
            {
                Connections = connections ?? []
            };
        }

        if (rootNode is JsonObject jsonObject)
        {
            if (jsonObject.ContainsKey(nameof(ConnectionPageState.Connections)))
            {
                var state = _jsonSerializerService.Deserialize<ConnectionPageState>(json);
                if (state != null)
                {
                    return state;
                }
            }
            else if (jsonObject.ContainsKey(nameof(ConnectionState.Host)) || jsonObject.ContainsKey(nameof(ConnectionState.Name)))
            {
                var singleConnection = _jsonSerializerService.Deserialize<ConnectionState>(json);
                if (singleConnection != null)
                {
                    return new ConnectionPageState
                    {
                        Connections = [singleConnection]
                    };
                }
            }
        }

        throw new InvalidDataException("The selected file does not contain valid connection settings.");
    }
}
