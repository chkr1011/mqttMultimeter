using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace mqttMultimeter.Text;

public static class Utf8PayloadDecoder
{
    public const string InvalidUtf8Marker = "[mqttMultimeter:INVALID_UTF8]";

    public static string? DecodeStrictOrNull(ReadOnlySequence<byte> payload, int maxByteCount = 65_536)
    {
        if (payload.IsEmpty)
        {
            return string.Empty;
        }

        var length = (int)Math.Min(payload.Length, maxByteCount);
        var slice = payload.Slice(0, length);

        if (slice.IsSingleSegment)
        {
            return DecodeStrictSpanOrNull(slice.FirstSpan, slice.Length < payload.Length);
        }

        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            slice.CopyTo(rented);
            return DecodeStrictSpanOrNull(rented.AsSpan(0, length), slice.Length < payload.Length);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public static string DecodePreview(ReadOnlySpan<byte> payload, int maxByteCount = 1024, int maxCharLength = 128)
    {
        if (payload.IsEmpty)
        {
            return string.Empty;
        }

        var truncatedByBytes = payload.Length > maxByteCount;
        var span = truncatedByBytes ? payload[..maxByteCount] : payload;

        var text = DecodeStrictSpanOrNull(span, allowIncompleteTrailingSequence: truncatedByBytes);
        if (text is null)
        {
            return InvalidUtf8Marker;
        }

        var collapsed = CollapseWhitespace(text, maxCharLength, out var truncatedByChars);
        return (truncatedByBytes || truncatedByChars) && collapsed.Length > 0
            ? collapsed + "…"
            : collapsed;
    }

    static string? DecodeStrictSpanOrNull(ReadOnlySpan<byte> bytes, bool allowIncompleteTrailingSequence)
    {
        var validSpan = allowIncompleteTrailingSequence ? TrimIncompleteTrailingUtf8Sequence(bytes) : bytes;
        if (allowIncompleteTrailingSequence && validSpan.IsEmpty && !bytes.IsEmpty)
        {
            return null;
        }

        return Utf8.IsValid(validSpan) ? Encoding.UTF8.GetString(validSpan) : null;
    }

    static ReadOnlySpan<byte> TrimIncompleteTrailingUtf8Sequence(ReadOnlySpan<byte> bytes)
    {
        // If slicing mid-stream cut a multi-byte UTF-8 sequence (up to 3 bytes),
        // trim only an incomplete trailing multi-byte sequence while still rejecting malformed bytes.
        if (Utf8.IsValid(bytes))
        {
            return bytes;
        }

        var maxTrim = Math.Min(3, bytes.Length);
        for (var trim = 1; trim <= maxTrim; trim++)
        {
            var candidate = bytes[..^trim];
            if (Utf8.IsValid(candidate) && IsPotentialIncompleteUtf8Tail(bytes[^trim..]))
            {
                return candidate;
            }
        }

        return [];
    }

    static bool IsPotentialIncompleteUtf8Tail(ReadOnlySpan<byte> tail)
    {
        var lead = tail[0];
        var expectedLength = lead switch
        {
            >= 0xC2 and <= 0xDF => 2,
            >= 0xE0 and <= 0xEF => 3,
            >= 0xF0 and <= 0xF4 => 4,
            _ => 0
        };

        if (expectedLength <= tail.Length)
        {
            return false;
        }

        for (var i = 1; i < tail.Length; i++)
        {
            if ((tail[i] & 0xC0) != 0x80)
            {
                return false;
            }
        }

        return true;
    }

    static string CollapseWhitespace(string input, int maxChars, out bool truncated)
    {
        var sb = new StringBuilder(Math.Min(input.Length, maxChars));
        var previousWasSpace = false;
        truncated = false;

        foreach (var ch in input)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (sb.Length > 0 && !previousWasSpace)
                {
                    if (sb.Length >= maxChars)
                    {
                        truncated = true;
                        break;
                    }

                    sb.Append(' ');
                    previousWasSpace = true;
                }

                continue;
            }

            if (sb.Length >= maxChars)
            {
                truncated = true;
                break;
            }

            sb.Append(ch);
            previousWasSpace = false;
        }

        if (sb.Length > 0 && sb[^1] == ' ')
        {
            sb.Length--;
        }

        return sb.ToString();
    }
}
