using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using MessagePack;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Text;

namespace mqttMultimeter.Controls;

internal static class BuiltInBufferConverters
{
    static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static IReadOnlyList<BufferConverter> All { get; } =
    [
        new BufferConverter("Auto", null, _ => string.Empty),
        new BufferConverter("ASCII", null, b => Encoding.ASCII.GetString(b)),
        new BufferConverter("Base64", null, Convert.ToBase64String),
        new BufferConverter("Binary", null, BinaryEncoder.GetString),
        new BufferConverter("HEX", null, HexEncoder.GetString),
        new BufferConverter(
            "JSON",
            "source.json.comments",
            b => JsonSerializer.Serialize(JsonNode.Parse(b.AsSpan()), IndentedJsonOptions)),
        new BufferConverter(
            "MessagePack as JSON",
            "source.json.comments",
            b =>
            {
                var json = MessagePackSerializer.ConvertToJson(b);
                return JsonSerializerService.Instance?.Format(json)
                    ?? JsonSerializer.Serialize(JsonNode.Parse(json), IndentedJsonOptions);
            }),
        new BufferConverter("Picture", null, _ => "PICTURE"),
        new BufferConverter("RAW", null, _ => "RAW"),
        new BufferConverter(
            "Sparkplug B",
            "source.json.comments",
            b =>
            {
                var payload = Org.Eclipse.Tahu.Protobuf.Payload.Parser.ParseFrom(b);
                return JsonSerializer.Serialize(payload, IndentedJsonOptions);
            }),
        new BufferConverter("Unicode", null, b => Encoding.Unicode.GetString(b)),
        new BufferConverter("UTF-8", null, b => Encoding.UTF8.GetString(b)),
        new BufferConverter("UTF-32", null, b => Encoding.UTF32.GetString(b)),
        new BufferConverter(
            "XML",
            "text.xml",
            b =>
            {
                var xml = Encoding.UTF8.GetString(b);
                return XDocument.Parse(xml).ToString(SaveOptions.None);
            })
    ];
}
