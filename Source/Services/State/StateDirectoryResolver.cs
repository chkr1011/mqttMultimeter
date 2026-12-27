using System.Diagnostics;

namespace mqttMultimeter.Services.State;

internal static class StateDirectoryResolver
{
    public static string Resolve(string? customStateDirectory)
    {
        if (!string.IsNullOrEmpty(customStateDirectory))
        {
            Directory.CreateDirectory(customStateDirectory);
            return customStateDirectory;
        }

        var rootPath = OperatingSystem.IsWindows()
            ? GeneratePathForWindows()
            : GeneratePathForLinux();

        MigrateLegacyDirectory(rootPath);

        var statePath = Path.Combine(rootPath, "State");
        Directory.CreateDirectory(statePath);
        return statePath;
    }

    static string GeneratePathForLinux()
    {
        // Follow the XDG Base Directory Specification:
        // https://specifications.freedesktop.org/basedir-spec/basedir-spec-latest.html
        var path = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(path))
        {
            path = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(path))
            {
                path = "~";
            }

            path = Path.Combine(path, ".config");
        }

        return Path.Combine(path, "mqtt-multimeter");
    }

    static string GeneratePathForWindows()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "mqtt-multimeter");
    }

    static void MigrateLegacyDirectory(string destinationPath)
    {
        try
        {
            // The first version of the app was named "MQTTnetApp".
            var legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".MQTTnetApp");
            if (!Directory.Exists(legacyPath))
            {
                return;
            }

            if (Directory.Exists(destinationPath))
            {
                Directory.Move(destinationPath, destinationPath + "-backup-" + Guid.NewGuid());
            }

            Directory.Move(legacyPath, destinationPath);
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
        }
    }
}
