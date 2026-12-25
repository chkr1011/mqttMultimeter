namespace mqttMultimeter.Text;

public static class HexEncoder
{
    public static string GetString(byte[]? buffer)
    {
        return buffer is null or [] ? string.Empty : Convert.ToHexStringLower(buffer);
    }
}