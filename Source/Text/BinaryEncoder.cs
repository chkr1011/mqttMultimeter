namespace mqttMultimeter.Text;

public static class BinaryEncoder
{
    public static string GetString(byte[]? buffer)
    {
        if (buffer is null or [])
        {
            return string.Empty;
        }

        return string.Create(buffer.Length * 8, buffer, static (span, bytes) =>
        {
            var pos = 0;
            foreach (var @byte in bytes)
            {
                for (var i = 0; i < 8; i++)
                {
                    span[pos++] = (@byte & (1 << i)) > 0 ? '1' : '0';
                }
            }
        });
    }
}