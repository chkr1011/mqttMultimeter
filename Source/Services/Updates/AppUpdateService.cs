using System.Reflection;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService(JsonSerializerService jsonSerializerService)
{
    readonly JsonSerializerService _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));

    public Version CurrentVersion { get; } = typeof(Program).Assembly.GetName().Version!;

    public string CurrentVersionDisplay { get; } = GetCurrentVersionDisplay();

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    public string? LatestVersionDisplay { get; private set; }

    public static bool IsNewerVersion(Version latest, Version current)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(current);

        return NormalizeVersion(latest) > NormalizeVersion(current);
    }

    public void EnableUpdateChecks()
    {
        Task.Run(DoUpdateChecks);
    }

    async Task DoUpdateChecks()
    {
        using var httpClient = new HttpClient();
        while (true)
        {
            try
            {
                using var request = new HttpRequestMessage
                {
                    RequestUri = new Uri("https://api.github.com/repos/chkr1011/mqttMultimeter/releases")
                };

                request.Headers.UserAgent.ParseAdd("mqttMultimeter");

                using var response = await httpClient.SendAsync(request).ConfigureAwait(false);
                var releasesJson = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                var releases = _jsonSerializerService.Deserialize<Releases>(releasesJson);
                var latestReleaseName = releases?.FirstOrDefault()?.Name ?? string.Empty;
                var trimmedVersion = latestReleaseName.TrimStart('v');

                // Remove the "v" from the version from GitHub. Then it can be safely parsed.
                LatestVersion = Version.Parse(trimmedVersion);
                LatestVersionDisplay = trimmedVersion;

                IsUpdateAvailable = IsNewerVersion(LatestVersion, CurrentVersion);
            }
            catch
            {
                // Do nothing for now.
            }
            finally
            {
                await Task.Delay(TimeSpan.FromMinutes(5));
            }
        }
    }

    public static string GetCurrentVersionDisplay()
    {
        var informationalVersion = typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            var plusIndex = informationalVersion.IndexOf('+');
            return plusIndex >= 0 ? informationalVersion[..plusIndex] : informationalVersion;
        }

        return typeof(Program).Assembly.GetName().Version?.ToString() ?? string.Empty;
    }

    static Version NormalizeVersion(Version version)
    {
        return new Version(
            version.Major,
            version.Minor,
            version.Build < 0 ? 0 : version.Build,
            version.Revision < 0 ? 0 : version.Revision);
    }
}
