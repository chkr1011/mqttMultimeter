using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Jint;
using Jint.Native;

namespace mqttMultimeter.Services.Scripting;

internal static class JsClrValueConverter
{
    public static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static object? SanitizeForStore(object? value)
    {
        return value switch
        {
            null => null,
            JsValue jsValue => ConvertJsValueToClr(jsValue),
            JsonElement jsonElement => ConvertJsonElementToClr(jsonElement),
            bool or string or int or long or double or float or decimal => value,
            byte[] bytes => bytes.ToArray(),
            IDictionary<string, object?> stringDict => SanitizeStringDictionary(stringDict),
            IDictionary dict => SanitizeUntypedDictionary(dict),
            IEnumerable enumerable => SanitizeEnumerable(enumerable),
            _ => value.ToString()
        };
    }

    public static object? ConvertJsValueToClr(JsValue value)
    {
        if (value.IsUndefined() || value.IsNull())
        {
            return null;
        }

        if (value.IsBoolean())
        {
            return value.AsBoolean();
        }

        if (value.IsNumber())
        {
            var number = value.AsNumber();
            if (!double.IsNaN(number) && !double.IsInfinity(number) && number == Math.Truncate(number) &&
                number is >= long.MinValue and <= long.MaxValue)
            {
                return (long)number;
            }

            return number;
        }

        if (value.IsString())
        {
            return value.AsString();
        }

        if (value.IsUint8Array())
        {
            return value.AsUint8Array().ToArray();
        }

        var exported = value.ToObject();
        return SanitizeForStore(exported);
    }

    public static object? ParseJsonToClr(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ConvertJsonElementToClr(document.RootElement);
    }

    public static object? ConvertJsonElementToClr(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.Array => element.EnumerateArray().Select(ConvertJsonElementToClr).ToArray(),
            JsonValueKind.Object => element.EnumerateObject()
                .ToDictionary(p => p.Name, p => ConvertJsonElementToClr(p.Value), StringComparer.Ordinal),
            _ => null
        };
    }

    public static byte[] ConvertPayloadToBytes(object? payload, out bool serializedFromObject)
    {
        serializedFromObject = false;

        if (payload is null)
        {
            return [];
        }

        if (payload is JsValue jsValue)
        {
            if (jsValue.IsNull() || jsValue.IsUndefined())
            {
                return [];
            }

            if (jsValue.IsUint8Array())
            {
                return jsValue.AsUint8Array().ToArray();
            }

            payload = ConvertJsValueToClr(jsValue);
        }

        switch (payload)
        {
            case null:
                return [];
            case byte[] bytes:
                return bytes;
            case string text:
                return Encoding.UTF8.GetBytes(text);
            case bool b:
                return Encoding.UTF8.GetBytes(b ? "true" : "false");
            case int or long or double or float or decimal:
                return Encoding.UTF8.GetBytes(Convert.ToString(payload, CultureInfo.InvariantCulture) ?? string.Empty);
            case object?[] arr when TryConvertNumericByteArray(arr, out var byteArray):
                return byteArray;
            default:
                serializedFromObject = true;
                return JsonSerializer.SerializeToUtf8Bytes(payload, CompactJsonOptions);
        }
    }

    public static string FormatConsoleValue(JsValue value)
    {
        if (value.IsUndefined())
        {
            return "undefined";
        }

        if (value.IsNull())
        {
            return "null";
        }

        if (value.IsString())
        {
            return value.AsString();
        }

        if (value.IsBoolean())
        {
            return value.AsBoolean() ? "true" : "false";
        }

        if (value.IsNumber())
        {
            return value.AsNumber().ToString(CultureInfo.InvariantCulture);
        }

        if (value.IsUint8Array())
        {
            var bytes = value.AsUint8Array();
            return $"Uint8Array({bytes.Length}) [{Convert.ToHexString(bytes)}]";
        }

        try
        {
            var clr = ConvertJsValueToClr(value);
            return JsonSerializer.Serialize(clr, CompactJsonOptions);
        }
        catch
        {
            return value.ToString();
        }
    }

    public static string? FormatReturnValue(object? clrValue, bool indented = true)
    {
        return clrValue switch
        {
            null => null,
            string s => s,
            bool b => b ? "true" : "false",
            int or long or double or float or decimal => Convert.ToString(clrValue, CultureInfo.InvariantCulture),
            byte[] bytes => Convert.ToHexString(bytes),
            _ => JsonSerializer.Serialize(clrValue, indented ? IndentedJsonOptions : CompactJsonOptions)
        };
    }

    static bool TryConvertNumericByteArray(object?[] items, out byte[] bytes)
    {
        if (items.Length == 0)
        {
            bytes = [];
            return true;
        }

        var buffer = new byte[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            switch (items[i])
            {
                case byte b:
                    buffer[i] = b;
                    break;
                case int n when n is >= 0 and <= 255:
                    buffer[i] = (byte)n;
                    break;
                case long l when l is >= 0 and <= 255:
                    buffer[i] = (byte)l;
                    break;
                case double d when d is >= 0 and <= 255 && d == Math.Truncate(d):
                    buffer[i] = (byte)d;
                    break;
                default:
                    bytes = [];
                    return false;
            }
        }

        bytes = buffer;
        return true;
    }

    static Dictionary<string, object?> SanitizeStringDictionary(IDictionary<string, object?> source)
    {
        var copy = new Dictionary<string, object?>(source.Count, StringComparer.Ordinal);
        foreach (var kvp in source)
        {
            copy[kvp.Key] = SanitizeForStore(kvp.Value);
        }

        return copy;
    }

    static Dictionary<string, object?> SanitizeUntypedDictionary(IDictionary source)
    {
        var copy = new Dictionary<string, object?>(source.Count, StringComparer.Ordinal);
        foreach (DictionaryEntry entry in source)
        {
            var key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty;
            copy[key] = SanitizeForStore(entry.Value);
        }

        return copy;
    }

    static object?[] SanitizeEnumerable(IEnumerable source)
    {
        var list = new List<object?>();
        foreach (var item in source)
        {
            list.Add(SanitizeForStore(item));
        }

        return [.. list];
    }
}
