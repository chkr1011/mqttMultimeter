using System.Text;

namespace mqttMultimeter.Controls;

internal static class BufferPayloadReader
{
    public static async Task<byte[]> ReadBytesAsync(
        string? payload,
        BufferFormat format,
        CancellationToken cancellationToken = default)
    {
        var text = payload ?? string.Empty;
        return format switch
        {
            BufferFormat.Plain => Encoding.UTF8.GetBytes(text),
            BufferFormat.Base64 => Convert.FromBase64String(text),
            BufferFormat.Path => await File.ReadAllBytesAsync(text, cancellationToken).ConfigureAwait(false),
            _ => throw new NotSupportedException($"Unsupported buffer format '{format}'.")
        };
    }
}
