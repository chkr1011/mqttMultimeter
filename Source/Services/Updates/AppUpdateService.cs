using System;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Services.Updates;

public sealed class AppUpdateService
{
    readonly JsonSerializerService _jsonSerializerService;

    public AppUpdateService(JsonSerializerService jsonSerializerService)
    {
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));

        CurrentVersion = typeof(Program).Assembly.GetName().Version!;
    }

    public Version CurrentVersion { get; }

    public bool IsUpdateAvailable { get; private set; }

    public Version? LatestVersion { get; private set; }

    public void EnableUpdateChecks()
    {
        if (IsInstalledAsPackage())
        {
            // The Microsoft Store updates the app on its own.
            return;
        }

        Task.Run(DoUpdateChecks);
    }

    static bool IsInstalledAsPackage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        const int appModelErrorNoPackage = 15700;

        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != appModelErrorNoPackage;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);

    async Task DoUpdateChecks()
    {
        using (var httpClient = new HttpClient())
        {
            while (true)
            {
                try
                {
                    var request = new HttpRequestMessage
                    {
                        RequestUri = new Uri("https://api.github.com/repos/chkr1011/mqttMultimeter/releases")
                    };

                    request.Headers.UserAgent.ParseAdd("mqttMultimeter");

                    var response = await httpClient.SendAsync(request).ConfigureAwait(false);
                    var releasesJson = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    var releases = _jsonSerializerService.Deserialize<Releases>(releasesJson);
                    var latestReleaseName = releases?.First().Name ?? string.Empty;

                    // Remove the "v" from the version from GitHub. Then it can be safely parsed.
                    LatestVersion = Version.Parse(latestReleaseName.TrimStart('v'));

                    IsUpdateAvailable = LatestVersion > CurrentVersion;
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
    }
}