using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService : BackgroundService, IAsyncDisposable
{
    // For example when the app starts before the network is ready.
    static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    readonly IAppPackage _appPackage;
    readonly JsonSerializerService _jsonSerializerService;
    readonly ILogger<AppUpdateService> _logger;
    readonly SemaphoreSlim _settingsChanged = new(0);

    volatile UpdateSettings _settings;

    public AppUpdateService(JsonSerializerService jsonSerializerService,
        IAppPackage appPackage,
        StateService stateService,
        ILogger<AppUpdateService> logger)
    {
        ArgumentNullException.ThrowIfNull(stateService);

        _appPackage = appPackage ?? throw new ArgumentNullException(nameof(appPackage));
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        stateService.TryGet(UpdateSettings.Key, out UpdateSettings? settings);
        _settings = settings ?? new UpdateSettings();
        stateService.Saving += (_, e) => e.StateService.Set(UpdateSettings.Key, _settings);

        CurrentVersion = typeof(Program).Assembly.GetName().Version!;
    }

    public Version CurrentVersion { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    /// <summary>
    /// Changes take effect at once. They only cause a check when one is due.
    /// </summary>
    public UpdateSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value ?? throw new ArgumentNullException(nameof(value));
            _settingsChanged.Release();
        }
    }

    /// <summary>
    /// Called by the container. <see cref="BackgroundService.Dispose" /> only requests the
    /// cancellation, so wait here until the running check has really ended.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_appPackage.IsPackaged)
        {
            // Whoever installed the package also updates it.
            return;
        }

        using var httpClient = new HttpClient();
        long? lastCheck = null;
        var hasLastCheckFailed = false;

        while (true)
        {
            var settings = _settings;
            var wait = Timeout.InfiniteTimeSpan;

            if (settings.IsCheckEnabled)
            {
                var interval = hasLastCheckFailed ? RetryInterval : settings.CheckInterval;
                wait = lastCheck == null ? TimeSpan.Zero : interval - Stopwatch.GetElapsedTime(lastCheck.Value);

                if (wait <= TimeSpan.Zero)
                {
                    hasLastCheckFailed = !await CheckForUpdate(httpClient, stoppingToken).ConfigureAwait(false);
                    lastCheck = Stopwatch.GetTimestamp();
                    continue;
                }
            }

            // Ends when the next check is due or when the settings have changed.
            await _settingsChanged.WaitAsync(wait, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Returns false when the check has failed.
    /// </summary>
    async Task<bool> CheckForUpdate(HttpClient httpClient, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage
            {
                RequestUri = new Uri("https://api.github.com/repos/chkr1011/mqttMultimeter/releases/latest")
            };

            request.Headers.UserAgent.ParseAdd("mqttMultimeter");

            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var releaseJson = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            var latestRelease = _jsonSerializerService.Deserialize<Release>(releaseJson);
            var latestReleaseName = latestRelease?.Name ?? string.Empty;

            // Remove the "v" from the version from GitHub. Then it can be safely parsed.
            LatestVersion = Version.Parse(latestReleaseName.TrimStart('v'));

            IsUpdateAvailable = LatestVersion > CurrentVersion;
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Being offline or an unexpected answer is no problem. The next check tries again.
            _logger.LogDebug(exception, "Checking for updates failed.");
            return false;
        }
    }
}
