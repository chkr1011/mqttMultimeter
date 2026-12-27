using System.Text.RegularExpressions;

namespace mqttMultimeter.Services.Secrets;

public static partial class EnvironmentVariableResolver
{
    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex VariableReferenceRegex();

    public static bool ContainsReference(string? value)
    {
        return !string.IsNullOrEmpty(value) && VariableReferenceRegex().IsMatch(value);
    }

    public static string Resolve(string? value, Func<string, string?>? getEnvironmentVariable = null)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains("${", StringComparison.Ordinal))
        {
            return value ?? string.Empty;
        }

        var lookup = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;

        return VariableReferenceRegex().Replace(value, match =>
        {
            var variableName = match.Groups[1].Value;
            var resolved = lookup(variableName);

            if (resolved is null)
            {
                throw new InvalidOperationException(
                    $"Environment variable '{variableName}' is not set. Define it before connecting or update the connection settings.");
            }

            return resolved;
        });
    }
}
