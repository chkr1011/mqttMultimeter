using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace mqttMultimeter.Services.Data;

public sealed class JsonSerializerService
{
    // A null for a list that is never null is an error here and not later where the list is used.
    readonly JsonSerializerOptions _deserializationOptions = new()
    {
        RespectNullableAnnotations = true
    };

    readonly JsonSerializerOptions _serializationOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public JsonSerializerService()
    {
        Instance = this;
    }

    // This instance is used within controls where DI is not possible.
    public static JsonSerializerService? Instance { get; private set; }

    public TGraph? Deserialize<TGraph>(string json)
    {
        return JsonSerializer.Deserialize<TGraph>(json, _deserializationOptions);
    }

    public TGraph? Deserialize<TGraph>(JsonNode? node)
    {
        return node is null ? default : node.Deserialize<TGraph>(_deserializationOptions);
    }

    public string Format(string json)
    {
        var jsonNode = JsonNode.Parse(json);
        return JsonSerializer.Serialize(jsonNode, _serializationOptions);
    }

    public JsonNode? SerializeToNode(object? graph)
    {
        return JsonSerializer.SerializeToNode(graph, _serializationOptions);
    }

    public string SerializeToString(object? graph)
    {
        return JsonSerializer.Serialize(graph, _serializationOptions);
    }
}
