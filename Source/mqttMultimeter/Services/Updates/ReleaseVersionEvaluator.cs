using System.Reflection;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

internal sealed record UpdateCheckResult(
    Version? LatestVersion,
    string? LatestVersionDisplay,
    string LatestReleaseUrl,
    IReadOnlyList<UpdateReleaseInfo> PendingReleases)
{
    public static UpdateCheckResult Empty { get; } = new(null, null, AppUpdateService.ReleasesUrl, []);

    public bool IsUpdateAvailable => PendingReleases.Count > 0;
}

internal static class ReleaseVersionEvaluator
{
    const string FlatpakIdEnvironmentVariable = "FLATPAK_ID";
    const string FlatpakInfoPath = "/.flatpak-info";

    public static bool IsNewerVersion(Version latest, Version current)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(current);

        return NormalizeVersion(latest) > NormalizeVersion(current);
    }

    public static bool IsDisabledByEnvironment(
        Func<string, string?> getEnvironmentVariable,
        Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(fileExists);

        var envValue = getEnvironmentVariable(AppUpdateService.DisableUpdateCheckEnvironmentVariable)?.Trim();
        if (string.Equals(envValue, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(envValue, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(envValue, "yes", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(getEnvironmentVariable(FlatpakIdEnvironmentVariable)) ||
               fileExists(FlatpakInfoPath);
    }

    public static UpdateCheckResult EvaluateReleases(IEnumerable<Release>? releases, Version currentVersion)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);

        if (releases is null)
        {
            return UpdateCheckResult.Empty;
        }

        var parsedByNormalizedVersion = new Dictionary<Version, UpdateReleaseInfo>();

        foreach (var release in releases)
        {
            if (release is null || release.Draft || release.Prerelease)
            {
                continue;
            }

            if (!TryParseReleaseVersion(release, out var version, out var versionDisplay))
            {
                continue;
            }

            var normalized = NormalizeVersion(version);
            if (parsedByNormalizedVersion.ContainsKey(normalized))
            {
                continue;
            }

            var changelog = NormalizeChangelog(release.Body);
            var releaseUrl = IsValidHttpsUrl(release.HtmlUrl) ? release.HtmlUrl : null;

            parsedByNormalizedVersion[normalized] = new UpdateReleaseInfo(
                version,
                versionDisplay,
                release.PublishedAt,
                changelog,
                releaseUrl);
        }

        if (parsedByNormalizedVersion.Count == 0)
        {
            return UpdateCheckResult.Empty;
        }

        var orderedReleases = parsedByNormalizedVersion
            .OrderByDescending(pair => pair.Key)
            .Select(pair => pair.Value)
            .ToList();

        var latest = orderedReleases[0];
        var pendingReleases = orderedReleases
            .Where(release => IsNewerVersion(release.Version, currentVersion))
            .ToList();

        return new UpdateCheckResult(
            latest.Version,
            latest.VersionDisplay,
            latest.ReleaseUrl ?? AppUpdateService.ReleasesUrl,
            pendingReleases);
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

    public static bool IsValidHttpsUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    static bool TryParseReleaseVersion(Release release, out Version version, out string versionDisplay)
    {
        string?[] candidates = [release.TagName, release.Name];

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var trimmed = candidate.Trim().TrimStart('v', 'V');
            if (Version.TryParse(trimmed, out var parsed))
            {
                version = parsed;
                versionDisplay = trimmed;
                return true;
            }
        }

        version = null!;
        versionDisplay = string.Empty;
        return false;
    }

    static string NormalizeChangelog(string? body)
    {
        return string.IsNullOrWhiteSpace(body)
            ? "No changelog provided."
            : body.Replace("\r\n", "\n").Trim();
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
