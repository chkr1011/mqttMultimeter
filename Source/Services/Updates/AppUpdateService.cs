using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService
{
    public const string ReleasesUrl = "https://github.com/chkr1011/mqttMultimeter/releases";

    public const string DisableUpdateCheckEnvironmentVariable = "MQTT_MULTIMETER_DISABLE_UPDATE_CHECK";

    const string FlatpakIdEnvironmentVariable = "FLATPAK_ID";
    const string FlatpakInfoPath = "/.flatpak-info";
    const string GitHubReleasesApiUrl = "https://api.github.com/repos/chkr1011/mqttMultimeter/releases?per_page=100";

    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    readonly JsonSerializerService _jsonSerializerService;
    readonly Func<CancellationToken, Task<string>> _fetchReleasesJsonAsync;
    readonly Action<string> _openUrl;

    int _startupCheckStarted;

    public AppUpdateService(JsonSerializerService jsonSerializerService, IStateService stateService)
        : this(
            jsonSerializerService,
            stateService,
            typeof(Program).Assembly.GetName().Version!,
            GetCurrentVersionDisplay(),
            FetchReleasesFromGitHubAsync,
            LaunchUrl,
            // The Microsoft Store updates the app itself.
            IsDisabledByEnvironment(Environment.GetEnvironmentVariable, File.Exists) || WindowsAppPackage.IsCurrentProcessPackaged())
    {
    }

    internal AppUpdateService(
        JsonSerializerService jsonSerializerService,
        IStateService stateService,
        Version currentVersion,
        string currentVersionDisplay,
        Func<CancellationToken, Task<string>> fetchReleasesJsonAsync,
        Action<string>? openUrl = null,
        bool isUpdateCheckExternallyDisabled = false)
    {
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));
        ArgumentNullException.ThrowIfNull(stateService);

        CurrentVersion = currentVersion ?? throw new ArgumentNullException(nameof(currentVersion));
        CurrentVersionDisplay = currentVersionDisplay ?? throw new ArgumentNullException(nameof(currentVersionDisplay));
        _fetchReleasesJsonAsync = fetchReleasesJsonAsync ?? throw new ArgumentNullException(nameof(fetchReleasesJsonAsync));
        _openUrl = openUrl ?? LaunchUrl;
        IsUpdateCheckExternallyDisabled = isUpdateCheckExternallyDisabled;

        stateService.Saving += SaveState;
        LoadState(stateService);
    }

    public event EventHandler? UpdateCheckCompleted;

    public event EventHandler? SettingsChanged;

    public bool IsUpdateCheckExternallyDisabled { get; }

    public bool IsAutomaticUpdateCheckEnabled => !IsUpdateCheckExternallyDisabled && _isAutomaticUpdateCheckEnabled;

    public bool HasCompletedUpdateCheck { get; private set; }

    bool _isAutomaticUpdateCheckEnabled = true;

    public Version CurrentVersion { get; }

    public string CurrentVersionDisplay { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    public string? LatestVersionDisplay { get; private set; }

    public string LatestReleaseUrl { get; private set; } = ReleasesUrl;

    public IReadOnlyList<UpdateReleaseInfo> PendingReleases { get; private set; } = [];

    public static bool IsNewerVersion(Version latest, Version current)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(current);

        return NormalizeVersion(latest) > NormalizeVersion(current);
    }

    public void SetAutomaticUpdateCheckEnabled(bool enabled)
    {
        if (IsUpdateCheckExternallyDisabled || _isAutomaticUpdateCheckEnabled == enabled)
        {
            return;
        }

        _isAutomaticUpdateCheckEnabled = enabled;

        if (!enabled)
        {
            IsUpdateAvailable = false;
            PendingReleases = [];
            UpdateCheckCompleted?.Invoke(this, EventArgs.Empty);
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    internal static bool IsDisabledByEnvironment(Func<string, string?> getEnvironmentVariable, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(fileExists);

        var envValue = getEnvironmentVariable(DisableUpdateCheckEnvironmentVariable)?.Trim();
        if (string.Equals(envValue, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(envValue, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(envValue, "yes", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(getEnvironmentVariable(FlatpakIdEnvironmentVariable)) ||
            fileExists(FlatpakInfoPath))
        {
            return true;
        }

        return false;
    }

    public void StartUpdateCheck()
    {
        if (!IsAutomaticUpdateCheckEnabled)
        {
            return;
        }

        if (Interlocked.Exchange(ref _startupCheckStarted, 1) != 0)
        {
            return;
        }

        _ = Task.Run(() => CheckForUpdatesAsync(CancellationToken.None));
    }

    public async Task CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var releasesJson = await _fetchReleasesJsonAsync(cancellationToken).ConfigureAwait(false);
            var releases = _jsonSerializerService.Deserialize<Releases>(releasesJson);
            var result = EvaluateReleases(releases, CurrentVersion);

            LatestVersion = result.LatestVersion;
            LatestVersionDisplay = result.LatestVersionDisplay;
            LatestReleaseUrl = result.LatestReleaseUrl;
            PendingReleases = result.PendingReleases;
            IsUpdateAvailable = result.IsUpdateAvailable;
            HasCompletedUpdateCheck = true;
        }
        catch
        {
            // Ignore network or parsing failures so startup is never disrupted.
        }
        finally
        {
            UpdateCheckCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OpenDownloadPage()
    {
        var targetUrl = IsValidHttpsUrl(LatestReleaseUrl) ? LatestReleaseUrl : ReleasesUrl;
        _openUrl(targetUrl);
    }

    public void OpenReleasesUrl()
    {
        _openUrl(ReleasesUrl);
    }

    internal static UpdateCheckResult EvaluateReleases(IEnumerable<Release>? releases, Version currentVersion)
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
            latest.ReleaseUrl ?? ReleasesUrl,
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

    static async Task<string> FetchReleasesFromGitHubAsync(CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient
        {
            Timeout = RequestTimeout
        };

        using var request = new HttpRequestMessage(HttpMethod.Get, GitHubReleasesApiUrl);
        request.Headers.UserAgent.ParseAdd("mqttMultimeter");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    static bool TryParseReleaseVersion(Release release, out Version version, out string versionDisplay)
    {
        var candidates = new[] { release.TagName, release.Name };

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
        if (string.IsNullOrWhiteSpace(body))
        {
            return "No changelog provided.";
        }

        return body.Replace("\r\n", "\n").Trim();
    }

    static bool IsValidHttpsUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    static void LaunchUrl(string url)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }

    void LoadState(IStateService stateService)
    {
        if (stateService.TryGet<UpdateSettingsState>(UpdateSettingsState.Key, out var state) && state is not null)
        {
            _isAutomaticUpdateCheckEnabled = state.CheckForUpdatesOnStartup;
        }
        else
        {
            _isAutomaticUpdateCheckEnabled = true;
        }
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        var state = new UpdateSettingsState
        {
            CheckForUpdatesOnStartup = _isAutomaticUpdateCheckEnabled
        };

        eventArgs.StateService.Set(UpdateSettingsState.Key, state);
    }

    static Version NormalizeVersion(Version version)
    {
        return new Version(
            version.Major,
            version.Minor,
            version.Build < 0 ? 0 : version.Build,
            version.Revision < 0 ? 0 : version.Revision);
    }

    internal sealed record UpdateCheckResult(
        Version? LatestVersion,
        string? LatestVersionDisplay,
        string LatestReleaseUrl,
        IReadOnlyList<UpdateReleaseInfo> PendingReleases)
    {
        public static UpdateCheckResult Empty { get; } = new(null, null, ReleasesUrl, []);

        public bool IsUpdateAvailable => PendingReleases.Count > 0;
    }
}
