using System.Globalization;
using System.Text;
using System.Text.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace mqttMultimeter.Services.Charting;

public sealed record JsonPathPreviewResult(
    bool IsMatched,
    string DisplayText,
    PlottableFieldKind? Kind = null,
    double? NumericValue = null);

/// <summary>
/// Extracts numeric, boolean, and discrete state values from scalar or JSON MQTT payloads
/// using Json.NET JSONPath syntax (<see cref="JToken.SelectTokens(string)"/>) and discovers plottable fields.
/// </summary>
public static class PayloadValueExtractor
{
    const int MaxDiscoveryDepth = 6;
    const int MaxDiscoveredFields = 64;
    const int MaxDiscreteStateLength = 32;
    const int MaxPayloadBytesForExtraction = 256 * 1024;

    public static bool TryExtractValue(
        ReadOnlySpan<byte> payload,
        string? jsonPath,
        DiscreteStateMapper? stateMapper,
        out double value,
        out PlottableFieldKind kind,
        out string? rawStateLabel)
    {
        value = 0;
        kind = PlottableFieldKind.Number;
        rawStateLabel = null;

        if (payload.IsEmpty || payload.Length > MaxPayloadBytesForExtraction)
        {
            return false;
        }

        var trimmedPath = jsonPath?.Trim();
        if (!string.IsNullOrEmpty(trimmedPath))
        {
            return TryExtractFromJsonPath(payload, trimmedPath, stateMapper, out value, out kind, out rawStateLabel);
        }

        // Scalar payload extraction.
        string text;
        try
        {
            text = Encoding.UTF8.GetString(payload).Trim();
        }
        catch
        {
            return false;
        }

        if (text.Length == 0)
        {
            return false;
        }

        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            text = text[1..^1].Trim();
        }

        if (TryParseNumber(text, out value))
        {
            kind = PlottableFieldKind.Number;
            return true;
        }

        if (DiscreteStateMapper.TryParseWellKnownBinaryState(text, out var binVal, out var canonical))
        {
            kind = text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase)
                ? PlottableFieldKind.Boolean
                : PlottableFieldKind.DiscreteState;
            rawStateLabel = canonical;
            value = stateMapper is not null ? stateMapper.MapState(canonical) : binVal;
            return true;
        }

        if (stateMapper is not null && IsPlausibleDiscreteStateToken(text))
        {
            kind = PlottableFieldKind.DiscreteState;
            rawStateLabel = text;
            value = stateMapper.MapState(text);
            return true;
        }

        return false;
    }

    public static JsonPathPreviewResult EvaluateJsonPathPreview(byte[]? payload, string? jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return new JsonPathPreviewResult(false, "Enter a Json.NET path (e.g. $.sensors.temp or $.items[0].value)");
        }

        if (payload is null || payload.Length == 0)
        {
            return new JsonPathPreviewResult(false, "No payload available");
        }

        if (payload.Length > MaxPayloadBytesForExtraction)
        {
            return new JsonPathPreviewResult(false, "Payload exceeds preview limit");
        }

        string text;
        try
        {
            text = Encoding.UTF8.GetString(payload).Trim();
        }
        catch
        {
            return new JsonPathPreviewResult(false, "Payload is not valid UTF-8");
        }

        if (text.Length == 0 || text[0] is not '{' and not '[')
        {
            return new JsonPathPreviewResult(false, "Payload is not a JSON object or array");
        }

        JToken root;
        try
        {
            root = JToken.Parse(text);
        }
        catch (JsonReaderException ex)
        {
            return new JsonPathPreviewResult(false, $"Invalid JSON: {ex.Message}");
        }

        JToken? matched;
        try
        {
            matched = root.SelectTokens(jsonPath.Trim()).FirstOrDefault();
        }
        catch (Newtonsoft.Json.JsonException ex)
        {
            return new JsonPathPreviewResult(false, $"Invalid path: {ex.Message}");
        }

        if (matched is null)
        {
            return new JsonPathPreviewResult(false, "No match in current payload");
        }

        var previewMapper = new DiscreteStateMapper();
        if (TryConvertJToken(matched, previewMapper, out var num, out var kind, out var stateLabel))
        {
            var valText = kind == PlottableFieldKind.Number
                ? num.ToString("0.####", CultureInfo.InvariantCulture)
                : $"{stateLabel} ({num:0})";
            return new JsonPathPreviewResult(true, $"Match: {valText} ({kind})", kind, num);
        }

        return new JsonPathPreviewResult(false, $"Matched {matched.Type}, expected number, boolean, or state string");
    }

    public static IReadOnlyList<DiscoveredPlottableField> DiscoverPlottableFields(byte[]? payload)
    {
        if (payload is null || payload.Length == 0 || payload.Length > MaxPayloadBytesForExtraction)
        {
            return [];
        }

        string text;
        try
        {
            text = Encoding.UTF8.GetString(payload).Trim();
        }
        catch
        {
            return [];
        }

        if (text.Length == 0)
        {
            return [];
        }

        if (text[0] is '{' or '[')
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var fields = new List<DiscoveredPlottableField>();
                WalkJsonElement(doc.RootElement, "$", 0, fields);
                return fields;
            }
            catch (System.Text.Json.JsonException)
            {
                return [];
            }
        }

        if (TryParseNumber(text, out var num))
        {
            return [new DiscoveredPlottableField(string.Empty, "(scalar value)", PlottableFieldKind.Number, text, num)];
        }

        if (DiscreteStateMapper.TryParseWellKnownBinaryState(text, out var bin, out var canonical))
        {
            var kind = text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase)
                ? PlottableFieldKind.Boolean
                : PlottableFieldKind.DiscreteState;
            return [new DiscoveredPlottableField(string.Empty, "(scalar state)", kind, canonical, bin)];
        }

        if (IsPlausibleDiscreteStateToken(text))
        {
            return [new DiscoveredPlottableField(string.Empty, "(scalar state)", PlottableFieldKind.DiscreteState, text, null)];
        }

        return [];
    }

    static bool TryExtractFromJsonPath(
        ReadOnlySpan<byte> payload,
        string jsonPath,
        DiscreteStateMapper? stateMapper,
        out double value,
        out PlottableFieldKind kind,
        out string? rawStateLabel)
    {
        value = 0;
        kind = PlottableFieldKind.Number;
        rawStateLabel = null;

        string text;
        try
        {
            text = Encoding.UTF8.GetString(payload).Trim();
        }
        catch
        {
            return false;
        }

        if (text.Length == 0 || text[0] is not '{' and not '[')
        {
            return false;
        }

        try
        {
            var root = JToken.Parse(text);
            var token = root.SelectTokens(jsonPath).FirstOrDefault();
            if (token is null)
            {
                return false;
            }

            return TryConvertJToken(token, stateMapper, out value, out kind, out rawStateLabel);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return false;
        }
    }

    static bool TryConvertJToken(
        JToken token,
        DiscreteStateMapper? stateMapper,
        out double value,
        out PlottableFieldKind kind,
        out string? rawStateLabel)
    {
        value = 0;
        kind = PlottableFieldKind.Number;
        rawStateLabel = null;

        switch (token.Type)
        {
            case JTokenType.Integer:
            case JTokenType.Float:
                value = token.Value<double>();
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    return false;
                }

                kind = PlottableFieldKind.Number;
                return true;

            case JTokenType.Boolean:
                var b = token.Value<bool>();
                kind = PlottableFieldKind.Boolean;
                rawStateLabel = b ? "true" : "false";
                value = stateMapper is not null ? stateMapper.MapState(rawStateLabel) : (b ? 1.0 : 0.0);
                return true;

            case JTokenType.String:
                var s = token.Value<string>()?.Trim();
                if (string.IsNullOrEmpty(s))
                {
                    return false;
                }

                if (TryParseNumber(s, out value))
                {
                    kind = PlottableFieldKind.Number;
                    return true;
                }

                if (DiscreteStateMapper.TryParseWellKnownBinaryState(s, out var binVal, out var canonical))
                {
                    kind = PlottableFieldKind.DiscreteState;
                    rawStateLabel = canonical;
                    value = stateMapper is not null ? stateMapper.MapState(canonical) : binVal;
                    return true;
                }

                if (stateMapper is not null && IsPlausibleDiscreteStateToken(s))
                {
                    kind = PlottableFieldKind.DiscreteState;
                    rawStateLabel = s;
                    value = stateMapper.MapState(s);
                    return true;
                }

                return false;

            default:
                return false;
        }
    }

    static void WalkJsonElement(
        JsonElement element,
        string currentPath,
        int depth,
        List<DiscoveredPlottableField> fields)
    {
        if (depth > MaxDiscoveryDepth || fields.Count >= MaxDiscoveredFields)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (fields.Count >= MaxDiscoveredFields)
                    {
                        break;
                    }

                    var childPath = AppendPropertyPath(currentPath, prop.Name);
                    WalkJsonElement(prop.Value, childPath, depth + 1, fields);
                }

                break;

            case JsonValueKind.Array:
                var len = Math.Min(element.GetArrayLength(), 16);
                for (var i = 0; i < len && fields.Count < MaxDiscoveredFields; i++)
                {
                    var childPath = $"{currentPath}[{i}]";
                    WalkJsonElement(element[i], childPath, depth + 1, fields);
                }

                break;

            case JsonValueKind.Number:
                if (currentPath != "$" &&
                    element.TryGetDouble(out var num) &&
                    !double.IsNaN(num) &&
                    !double.IsInfinity(num))
                {
                    fields.Add(new DiscoveredPlottableField(
                        currentPath,
                        currentPath,
                        PlottableFieldKind.Number,
                        num.ToString("0.####", CultureInfo.InvariantCulture),
                        num));
                }

                break;

            case JsonValueKind.True:
            case JsonValueKind.False:
                if (currentPath != "$")
                {
                    var boolVal = element.ValueKind == JsonValueKind.True;
                    fields.Add(new DiscoveredPlottableField(
                        currentPath,
                        currentPath,
                        PlottableFieldKind.Boolean,
                        boolVal ? "true" : "false",
                        boolVal ? 1.0 : 0.0));
                }

                break;

            case JsonValueKind.String:
                if (currentPath == "$")
                {
                    break;
                }

                var str = element.GetString()?.Trim();
                if (string.IsNullOrEmpty(str))
                {
                    break;
                }

                if (TryParseNumber(str, out var parsedNum))
                {
                    fields.Add(new DiscoveredPlottableField(
                        currentPath,
                        currentPath,
                        PlottableFieldKind.Number,
                        str,
                        parsedNum));
                }
                else if (DiscreteStateMapper.TryParseWellKnownBinaryState(str, out var binVal, out var canonical))
                {
                    fields.Add(new DiscoveredPlottableField(
                        currentPath,
                        currentPath,
                        PlottableFieldKind.DiscreteState,
                        canonical,
                        binVal));
                }

                break;
        }
    }

    static string AppendPropertyPath(string parentPath, string name)
    {
        if (name.Contains('.') || name.Contains('[') || name.Contains(' ') || name.Contains('\''))
        {
            var escaped = name.Replace("'", "\\'", StringComparison.Ordinal);
            return $"{parentPath}['{escaped}']";
        }

        return $"{parentPath}.{name}";
    }

    static bool TryParseNumber(string text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);
    }

    static bool IsPlausibleDiscreteStateToken(string text)
    {
        if (text.Length == 0 || text.Length > MaxDiscreteStateLength)
        {
            return false;
        }

        if (text[0] is '{' or '[' or '<')
        {
            return false;
        }

        foreach (var ch in text)
        {
            if (char.IsControl(ch) || ch == '\r' || ch == '\n')
            {
                return false;
            }
        }

        return true;
    }
}
