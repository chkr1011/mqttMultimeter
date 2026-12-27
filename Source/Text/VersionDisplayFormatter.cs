namespace mqttMultimeter.Text;

public static class VersionDisplayFormatter
{
    public static string FormatWithPrefix(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return string.Empty;
        }

        var trimmed = version.Trim();
        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? trimmed
            : $"v{trimmed}";
    }
}
