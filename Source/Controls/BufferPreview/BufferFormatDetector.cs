using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace mqttMultimeter.Controls;

public static class BufferFormatDetector
{
    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string DetectBestFormat(byte[]? buffer)
    {
        if (buffer is null || buffer.Length == 0)
        {
            return "UTF-8";
        }

        if (IsKnownImage(buffer))
        {
            return "Picture";
        }

        if (!TryDecodePrintableUtf8(buffer, out var text))
        {
            return "RAW";
        }

        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return "UTF-8";
        }

        if (LooksLikeJson(trimmed) && IsValidJson(trimmed))
        {
            return "JSON";
        }

        if (LooksLikeXml(trimmed) && IsValidXml(trimmed))
        {
            return "XML";
        }

        return "UTF-8";
    }

    static bool IsKnownImage(ReadOnlySpan<byte> data)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (data.Length >= 8
            && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47
            && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A)
        {
            return true;
        }

        // JPEG: FF D8 FF
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return true;
        }

        // GIF: GIF87a or GIF89a
        if (data.Length >= 6
            && data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F'
            && data[3] == (byte)'8' && (data[4] == (byte)'7' || data[4] == (byte)'9') && data[5] == (byte)'a')
        {
            return true;
        }

        // WebP: RIFF....WEBP
        if (data.Length >= 12
            && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
            && data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P')
        {
            return true;
        }

        // BMP: BM + minimum DIB header size
        if (data.Length >= 26 && data[0] == (byte)'B' && data[1] == (byte)'M')
        {
            return true;
        }

        return false;
    }

    static bool TryDecodePrintableUtf8(byte[] buffer, out string text)
    {
        try
        {
            var offset = buffer.Length >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
            text = StrictUtf8.GetString(buffer, offset, buffer.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }

        // Reject buffers containing NUL or non-whitespace ASCII control characters as binary.
        foreach (var ch in text)
        {
            if (ch == '\0' || (ch < 0x20 && ch != '\r' && ch != '\n' && ch != '\t'))
            {
                return false;
            }
        }

        return true;
    }

    static bool LooksLikeJson(string trimmed)
    {
        return (trimmed[0] == '{' && trimmed[^1] == '}')
            || (trimmed[0] == '[' && trimmed[^1] == ']');
    }

    static bool IsValidJson(string trimmed)
    {
        try
        {
            using var _ = JsonDocument.Parse(trimmed);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool LooksLikeXml(string trimmed)
    {
        return trimmed[0] == '<' && trimmed[^1] == '>';
    }

    static bool IsValidXml(string trimmed)
    {
        try
        {
            _ = XDocument.Parse(trimmed);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
