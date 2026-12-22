using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService : IDisposable
{
    static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    readonly IAppPackage _appPackage;
    readonly JsonSerializerService _jsonSerializerService;
    readonly CancellationTokenSource _shutdown = new();

    public AppUpdateService(JsonSerializerService jsonSerializerService, IAppPackage appPackage)
    {
        _appPackage = appPackage ?? throw new ArgumentNullException(nameof(appPackage));
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));

        CurrentVersion = typeof(Program).Assembly.GetName().Version!;
    }

    public Version CurrentVersion { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    public void EnableUpdateChecks()
    {
        if (_appPackage.IsPackaged)
        {
            // Whoever installed the package also updates it.
            return;
        }

        var cancellationToken = _shutdown.Token;
        Task.Run(() => DoUpdateChecks(cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Stops the update checks, including a request that is still running.
    /// </summary>
    public void Dispose()
    {
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    async Task DoUpdateChecks(CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient();
        using var timer = new PeriodicTimer(CheckInterval);

        try
        {
            do
            {
                await CheckForUpdate(httpClient, cancellationToken).ConfigureAwait(false);
            } while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    async Task CheckForUpdate(HttpClient httpClient, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage
            {
                RequestUri = new Uri("https://api.github.com/repos/chkr1011/mqttMultimeter/releases")
            };

            request.Headers.UserAgent.ParseAdd("mqttMultimeter");

            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var releasesJson = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            var releases = _jsonSerializerService.Deserialize<Releases>(releasesJson);
            var latestReleaseName = releases?.First().Name ?? string.Empty;

            // Remove the "v" from the version from GitHub. Then it can be safely parsed.
            LatestVersion = Version.Parse(latestReleaseName.TrimStart('v'));

            IsUpdateAvailable = LatestVersion > CurrentVersion;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Being offline or an unexpected answer is no problem. The next check tries again.
        }
    }
}
