using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Services.Updates.Model;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.Updates;

[TestClass]
public sealed class AppUpdateServiceTests
{
    [TestMethod]
    public void CurrentVersionDisplay_DoesNotContainSourceRevisionMetadata()
    {
        var service = new AppUpdateService(new JsonSerializerService(), new InMemoryStateService());

        Assert.IsFalse(string.IsNullOrWhiteSpace(service.CurrentVersionDisplay));
        Assert.DoesNotContain('+', service.CurrentVersionDisplay);
    }

    [TestMethod]
    [DataRow("2026.03.1", "2026.3.0.0", true)]
    [DataRow("2026.03.0", "2026.3.0.0", false)]
    [DataRow("2026.03.0", "2026.3.0", false)]
    [DataRow("2026.12.0", "1.10.0.318", true)]
    [DataRow("2027.01.0", "2026.12.5.0", true)]
    [DataRow("2026.12.0", "2027.1.0.0", false)]
    public void IsNewerVersion_HandlesCalendarAndLegacyVersions(string latestText, string currentText, bool expected)
    {
        var latest = Version.Parse(latestText);
        var current = Version.Parse(currentText);

        Assert.AreEqual(expected, AppUpdateService.IsNewerVersion(latest, current));
    }

    [TestMethod]
    public void EvaluateReleases_ReturnsAllNewerReleasesOrderedDescendingAndFiltersDraftsAndPrereleases()
    {
        var releases = new[]
        {
            new Release
            {
                TagName = "v2026.12.1",
                Draft = true,
                Body = "Draft changelog"
            },
            new Release
            {
                TagName = "v2026.12.2",
                Prerelease = true,
                Body = "Prerelease changelog"
            },
            new Release
            {
                TagName = "not-a-version",
                Name = "invalid",
                Body = "Invalid"
            },
            new Release
            {
                TagName = "v2026.11.0",
                Body = "Line 1\r\nLine 2",
                HtmlUrl = "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.11.0",
                PublishedAt = new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero)
            },
            new Release
            {
                TagName = "v2026.12.0",
                Body = "  Latest release notes  ",
                HtmlUrl = "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0",
                PublishedAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)
            },
            new Release
            {
                TagName = "v1.10.0.318",
                Body = "Current release"
            },
            new Release
            {
                TagName = "v1.9.0.290",
                Body = "Older release"
            }
        };

        var result = AppUpdateService.EvaluateReleases(releases, new Version(1, 10, 0, 318));

        Assert.IsTrue(result.IsUpdateAvailable);
        Assert.AreEqual(new Version(2026, 12, 0), result.LatestVersion);
        Assert.AreEqual("2026.12.0", result.LatestVersionDisplay);
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0", result.LatestReleaseUrl);
        Assert.HasCount(2, result.PendingReleases);
        Assert.AreEqual("2026.12.0", result.PendingReleases[0].VersionDisplay);
        Assert.AreEqual("Latest release notes", result.PendingReleases[0].Changelog);
        Assert.AreEqual("2026.11.0", result.PendingReleases[1].VersionDisplay);
        Assert.AreEqual("Line 1\nLine 2", result.PendingReleases[1].Changelog);
    }

    [TestMethod]
    public void EvaluateReleases_FallsBackToNameAndDefaultChangelogAndReleasesUrl()
    {
        var releases = new[]
        {
            new Release
            {
                TagName = null,
                Name = "v2026.12.0",
                Body = "   ",
                HtmlUrl = "http://insecure.example.com/release"
            }
        };

        var result = AppUpdateService.EvaluateReleases(releases, new Version(1, 10, 0, 318));

        Assert.IsTrue(result.IsUpdateAvailable);
        Assert.AreEqual("2026.12.0", result.LatestVersionDisplay);
        Assert.AreEqual(AppUpdateService.ReleasesUrl, result.LatestReleaseUrl);
        Assert.HasCount(1, result.PendingReleases);
        Assert.AreEqual("No changelog provided.", result.PendingReleases[0].Changelog);
    }

    [TestMethod]
    public async Task CheckForUpdatesAsync_PopulatesStateRaisesEventAndOpensDownloadPage()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "name": "v2026.12.0",
                                "body": "* Feature B",
                                "html_url": "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0",
                                "draft": false,
                                "prerelease": false
                              },
                              {
                                "tag_name": "v2026.11.0",
                                "name": "v2026.11.0",
                                "body": "* Feature A",
                                "html_url": "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.11.0",
                                "draft": false,
                                "prerelease": false
                              },
                              {
                                "tag_name": "v1.10.0.318",
                                "name": "v1.10.0.318",
                                "body": "* Old",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        string? openedUrl = null;
        var eventCount = 0;

        var service = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json),
            url => openedUrl = url);

        service.UpdateCheckCompleted += (_, _) => eventCount++;

        await service.CheckForUpdatesAsync();

        Assert.AreEqual(1, eventCount);
        Assert.IsTrue(service.IsUpdateAvailable);
        Assert.AreEqual("2026.12.0", service.LatestVersionDisplay);
        Assert.HasCount(2, service.PendingReleases);

        service.OpenDownloadPage();
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0", openedUrl);
    }

    [TestMethod]
    public async Task CheckForUpdatesAsync_HandlesFetchFailureGracefully()
    {
        var eventCount = 0;
        var service = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromException<string>(new InvalidOperationException("offline")));

        service.UpdateCheckCompleted += (_, _) => eventCount++;

        await service.CheckForUpdatesAsync();

        Assert.AreEqual(1, eventCount);
        Assert.IsFalse(service.IsUpdateAvailable);
        Assert.HasCount(0, service.PendingReleases);
    }

    [TestMethod]
    public async Task AutomaticUpdateCheckSetting_PersistsInStateAndSkipsStartupCheckWhenDisabled()
    {
        var state = new InMemoryStateService();
        state.Set(UpdateSettingsState.Key, new UpdateSettingsState { CheckForUpdatesOnStartup = false });

        var fetchCount = 0;
        var service = new AppUpdateService(
            new JsonSerializerService(),
            state,
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ =>
            {
                fetchCount++;
                return Task.FromResult("[]");
            });

        Assert.IsFalse(service.IsAutomaticUpdateCheckEnabled);

        service.StartUpdateCheck();
        await Task.Delay(50);
        Assert.AreEqual(0, fetchCount);

        service.SetAutomaticUpdateCheckEnabled(true);
        await state.Write();

        Assert.IsTrue(state.TryGet<UpdateSettingsState>(UpdateSettingsState.Key, out var saved));
        Assert.IsNotNull(saved);
        Assert.IsTrue(saved.CheckForUpdatesOnStartup);
    }

    [TestMethod]
    public async Task DisablingAutomaticUpdateCheck_ClearsPendingUpdateStatus()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "body": "* Change",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        var service = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json));

        await service.CheckForUpdatesAsync();
        Assert.IsTrue(service.IsUpdateAvailable);

        service.SetAutomaticUpdateCheckEnabled(false);

        Assert.IsFalse(service.IsAutomaticUpdateCheckEnabled);
        Assert.IsFalse(service.IsUpdateAvailable);
        Assert.HasCount(0, service.PendingReleases);
    }

    [TestMethod]
    [DataRow("1", null, false, true)]
    [DataRow("true", null, false, true)]
    [DataRow("YES", null, false, true)]
    [DataRow("0", null, false, false)]
    [DataRow("false", null, false, false)]
    [DataRow(null, "io.github.chkr1011.mqttMultimeter", false, true)]
    [DataRow(null, null, true, true)]
    [DataRow(null, null, false, false)]
    public void IsDisabledByEnvironment_DetectsCustomEnvVarAndFlatpak(
        string? envValue,
        string? flatpakId,
        bool hasFlatpakInfoFile,
        bool expected)
    {
        var result = AppUpdateService.IsDisabledByEnvironment(
            name => name switch
            {
                AppUpdateService.DisableUpdateCheckEnvironmentVariable => envValue,
                "FLATPAK_ID" => flatpakId,
                _ => null
            },
            path => path == "/.flatpak-info" && hasFlatpakInfoFile);

        Assert.AreEqual(expected, result);
    }

    [TestMethod]
    public async Task ExternallyDisabledUpdateCheck_PreventsStartupCheckAndCannotBeReenabled()
    {
        var fetchCount = 0;
        var service = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ =>
            {
                fetchCount++;
                return Task.FromResult("[]");
            },
            isUpdateCheckExternallyDisabled: true);

        Assert.IsTrue(service.IsUpdateCheckExternallyDisabled);
        Assert.IsFalse(service.IsAutomaticUpdateCheckEnabled);

        service.SetAutomaticUpdateCheckEnabled(true);
        Assert.IsFalse(service.IsAutomaticUpdateCheckEnabled);

        service.StartUpdateCheck();
        await Task.Delay(50);
        Assert.AreEqual(0, fetchCount);
    }
}
