using System.Globalization;
using System.Text;
using System.Text.Json;

namespace mqttMultimeter.Services.Charting;

/// <summary>
/// Extracts numeric, boolean, and discrete state values from scalar or JSON MQTT payloads
/// (supporting nested dot/bracket JSONPath expressions) and discovers plottable fields.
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

        var trimmedPath = NormalizePath(jsonPath);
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

        // Strip matching quotes if payload is a bare JSON string like "21.5" or "ON".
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

        // Allow mapping short non-JSON discrete scalar states (e.g. "idle", "heating") when a mapper is supplied.
        if (stateMapper is not null && IsPlausibleDiscreteStateToken(text))
        {
            kind = PlottableFieldKind.DiscreteState;
            rawStateLabel = text;
            value = stateMapper.MapState(text);
            return true;
        }

        return false;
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
                WalkJsonElement(doc.RootElement, string.Empty, 0, fields);
                return fields;
            }
            catch (JsonException)
            {
                return [];
            }
        }

        // Scalar payload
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
        string normalizedPath,
        DiscreteStateMapper? stateMapper,
        out double value,
        out PlottableFieldKind kind,
        out string? rawStateLabel)
    {
        value = 0;
        kind = PlottableFieldKind.Number;
        rawStateLabel = null;

        try
        {
            using var doc = JsonDocument.Parse(payload.ToArray());
            if (!TryResolveElement(doc.RootElement, normalizedPath, out var element))
            {
                return false;
            }

            return TryConvertJsonElement(element, stateMapper, out value, out kind, out rawStateLabel);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool TryResolveElement(JsonElement root, string normalizedPath, out JsonElement element)
    {
        element = root;
        var segments = ParsePathSegments(normalizedPath);
        if (segments.Count == 0)
        {
            return false;
        }

        foreach (var seg in segments)
        {
            if (seg.ArrayIndex.HasValue)
            {
                if (element.ValueKind != JsonValueKind.Array ||
                    seg.ArrayIndex.Value < 0 ||
                    seg.ArrayIndex.Value >= element.GetArrayLength())
                {
                    return false;
                }

                element = element[seg.ArrayIndex.Value];
            }
            else
            {
                if (element.ValueKind != JsonValueKind.Object ||
                    !TryGetPropertyCaseInsensitive(element, seg.PropertyName!, out element))
                {
                    return false;
                }
            }
        }

        return true;
    }

    static bool TryGetPropertyCaseInsensitive(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    static bool TryConvertJsonElement(
        JsonElement element,
        DiscreteStateMapper? stateMapper,
        out double value,
        out PlottableFieldKind kind,
        out string? rawStateLabel)
    {
        value = 0;
        kind = PlottableFieldKind.Number;
        rawStateLabel = null;

        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                if (element.TryGetDouble(out value) && !double.IsNaN(value) && !double.IsInfinity(value))
                {
                    kind = PlottableFieldKind.Number;
                    return true;
                }

                return false;

            case JsonValueKind.True:
                kind = PlottableFieldKind.Boolean;
                rawStateLabel = "true";
                value = stateMapper is not null ? stateMapper.MapState("true") : 1.0;
                return true;

            case JsonValueKind.False:
                kind = PlottableFieldKind.Boolean;
                rawStateLabel = "false";
                value = stateMapper is not null ? stateMapper.MapState("false") : 0.0;
                return true;

            case JsonValueKind.String:
                var s = element.GetString()?.Trim();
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

                    var childPath = string.IsNullOrEmpty(currentPath)
                        ? FormatPropertySegment(prop.Name)
                        : $"{currentPath}.{FormatPropertySegment(prop.Name)}";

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
                if (!string.IsNullOrEmpty(currentPath) &&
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
                if (!string.IsNullOrEmpty(currentPath))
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
                if (string.IsNullOrEmpty(currentPath))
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

    static string FormatPropertySegment(string name) =>
        name.Contains('.') || name.Contains('[') || name.Contains(' ')
            ? $"['{name}']"
            : name;

    static string NormalizePath(string? jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return string.Empty;
        }

        var trimmed = jsonPath.Trim();
        if (trimmed.StartsWith("$.", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }
        else if (trimmed.StartsWith('$'))
        {
            trimmed = trimmed[1..];
        }

        return trimmed.Trim();
    }

    readonly record struct PathSegment(string? PropertyName, int? ArrayIndex);

    static List<PathSegment> ParsePathSegments(string path)
    {
        var segments = new List<PathSegment>();
        var i = 0;

        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                i++;
                continue;
            }

            if (path[i] == '[')
            {
                var close = path.IndexOf(']', i + 1);
                if (close < 0)
                {
                    return [];
                }

                var inside = path.Substring(i + 1, close - i - 1).Trim();
                if ((inside.Length >= 2 && inside[0] == '\'' && inside[^1] == '\'') ||
                    (inside.Length >= 2 && inside[0] == '"' && inside[^1] == '"'))
                {
                    segments.Add(new PathSegment(inside[1..^1], null));
                }
                else if (int.TryParse(inside, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx))
                {
                    segments.Add(new PathSegment(null, idx));
                }
                else
                {
                    return [];
                }

                i = close + 1;
            }
            else
            {
                var start = i;
                while (i < path.Length && path[i] != '.' && path[i] != '[')
                {
                    i++;
                }

                var prop = path[start..i];
                if (prop.Length > 0)
                {
                    segments.Add(new PathSegment(prop, null));
                }
            }
        }

        return segments;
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
