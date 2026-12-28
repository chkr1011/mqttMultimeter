using System.Globalization;
using System.Text;

namespace mqttMultimeter.Controls;

internal readonly record struct HexDataInspectorSnapshot(
    string Length,
    string Offset,
    string Remaining,
    string Hex,
    string Binary8Bit,
    string Boolean,
    string Int8,
    string Int16,
    string UInt16,
    string Int32,
    string UInt32,
    string Int64,
    string UInt64,
    string Float32,
    string Float64,
    string Ascii,
    string Utf8,
    string Utf32)
{
    public static HexDataInspectorSnapshot FromBuffer(byte[]? data, int offset)
    {
        var length = data?.Length ?? 0;
        var remaining = Math.Max(0, length - offset - 1);
        var span = data is not null && offset >= 0 && offset < data.Length
            ? data.AsSpan(offset)
            : ReadOnlySpan<byte>.Empty;

        return new HexDataInspectorSnapshot(
            Length: length.ToString(CultureInfo.InvariantCulture),
            Offset: offset.ToString(CultureInfo.InvariantCulture),
            Remaining: remaining.ToString(CultureInfo.InvariantCulture),
            Hex: span.Length >= 1 ? Convert.ToHexString(span[..1]) : string.Empty,
            Binary8Bit: span.Length >= 1 ? FormatBits(span[0]) : string.Empty,
            Boolean: span.Length >= 1 ? (span[0] > 0).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Int8: span.Length >= 1 ? span[0].ToString(CultureInfo.InvariantCulture) : string.Empty,
            Int16: span.Length >= 2 ? BitConverter.ToInt16(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            UInt16: span.Length >= 2 ? BitConverter.ToUInt16(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Int32: span.Length >= 4 ? BitConverter.ToInt32(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            UInt32: span.Length >= 4 ? BitConverter.ToUInt32(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Int64: span.Length >= 8 ? BitConverter.ToInt64(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            UInt64: span.Length >= 8 ? BitConverter.ToUInt64(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Float32: span.Length >= 4 ? BitConverter.ToSingle(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Float64: span.Length >= 8 ? BitConverter.ToDouble(span).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Ascii: span.Length >= 1 ? Encoding.ASCII.GetString(span[..1]) : string.Empty,
            Utf8: span.Length >= 2 ? Encoding.UTF8.GetString(span[..2]) : string.Empty,
            Utf32: span.Length >= 4 ? Encoding.UTF32.GetString(span[..4]) : string.Empty);
    }

    public static string FormatBits(byte value)
    {
        return string.Create(9, value, static (span, b) =>
        {
            var pos = 0;
            for (var i = 7; i >= 0; i--)
            {
                span[pos++] = (b & (1 << i)) > 0 ? '1' : '0';
                if (i == 4)
                {
                    span[pos++] = '.';
                }
            }
        });
    }
}
