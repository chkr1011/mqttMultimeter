using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService : BackgroundService, IAsyncDisposable
{
    // Releases are rare, and GitHub allows only 60 anonymous requests per hour and IP address,
    // which all users behind the same router share.
    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(4);

    readonly IAppPackage _appPackage;
    readonly JsonSerializerService _jsonSerializerService;
    readonly ILogger<AppUpdateService> _logger;

    public AppUpdateService(JsonSerializerService jsonSerializerService, IAppPackage appPackage, ILogger<AppUpdateService> logger)
    {
        _appPackage = appPackage ?? throw new ArgumentNullException(nameof(appPackage));
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        CurrentVersion = typeof(Program).Assembly.GetName().Version!;
    }

    public Version CurrentVersion { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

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
        using var timer = new PeriodicTimer(CheckInterval);

        do
        {
            await CheckForUpdate(httpClient, stoppingToken).ConfigureAwait(false);
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    async Task CheckForUpdate(HttpClient httpClient, CancellationToken cancellationToken)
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
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Being offline or an unexpected answer is no problem. The next check tries again.
            _logger.LogDebug(exception, "Checking for updates failed.");
        }
    }
}
