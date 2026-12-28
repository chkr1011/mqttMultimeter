using mqttMultimeter.Common;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService
{
    public const string ReleasesUrl = "https://github.com/chkr1011/mqttMultimeter/releases";

    public const string DisableUpdateCheckEnvironmentVariable = "MQTT_MULTIMETER_DISABLE_UPDATE_CHECK";

    readonly JsonSerializerService _jsonSerializerService;
    readonly Func<CancellationToken, Task<string>> _fetchReleasesJsonAsync;
    readonly Action<string> _openUrl;

    bool _isAutomaticUpdateCheckEnabled = true;
    int _startupCheckStarted;

    public AppUpdateService(JsonSerializerService jsonSerializerService, IStateService stateService)
        : this(
            jsonSerializerService,
            stateService,
            typeof(Program).Assembly.GetName().Version!,
            GetCurrentVersionDisplay(),
            GitHubReleasesClient.FetchReleasesJsonAsync,
            url => BrowserLauncher.TryOpenUrl(url),
            IsDisabledByEnvironment(Environment.GetEnvironmentVariable, File.Exists))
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
        _openUrl = openUrl ?? (url => BrowserLauncher.TryOpenUrl(url));
        IsUpdateCheckExternallyDisabled = isUpdateCheckExternallyDisabled;

        stateService.Saving += SaveState;
        LoadState(stateService);
    }

    public event EventHandler? UpdateCheckCompleted;

    public event EventHandler? SettingsChanged;

    public bool IsUpdateCheckExternallyDisabled { get; }

    public bool IsAutomaticUpdateCheckEnabled => !IsUpdateCheckExternallyDisabled && _isAutomaticUpdateCheckEnabled;

    public bool HasCompletedUpdateCheck { get; private set; }

    public Version CurrentVersion { get; }

    public string CurrentVersionDisplay { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    public string? LatestVersionDisplay { get; private set; }

    public string LatestReleaseUrl { get; private set; } = ReleasesUrl;

    public IReadOnlyList<UpdateReleaseInfo> PendingReleases { get; private set; } = [];

    public static bool IsNewerVersion(Version latest, Version current) =>
        ReleaseVersionEvaluator.IsNewerVersion(latest, current);

    public static string GetCurrentVersionDisplay() =>
        ReleaseVersionEvaluator.GetCurrentVersionDisplay();

    internal static bool IsDisabledByEnvironment(
        Func<string, string?> getEnvironmentVariable,
        Func<string, bool> fileExists) =>
        ReleaseVersionEvaluator.IsDisabledByEnvironment(getEnvironmentVariable, fileExists);

    internal static UpdateCheckResult EvaluateReleases(IEnumerable<Release>? releases, Version currentVersion) =>
        ReleaseVersionEvaluator.EvaluateReleases(releases, currentVersion);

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
            var result = ReleaseVersionEvaluator.EvaluateReleases(releases, CurrentVersion);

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
        var targetUrl = ReleaseVersionEvaluator.IsValidHttpsUrl(LatestReleaseUrl) ? LatestReleaseUrl : ReleasesUrl;
        _openUrl(targetUrl);
    }

    public void OpenReleasesUrl()
    {
        _openUrl(ReleasesUrl);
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
        eventArgs.StateService.Set(UpdateSettingsState.Key, new UpdateSettingsState
        {
            CheckForUpdatesOnStartup = _isAutomaticUpdateCheckEnabled
        });
    }
}
