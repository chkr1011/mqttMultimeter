using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Info;

[TestClass]
public sealed class InfoPageViewModelTests
{
    [TestMethod]
    public void Constructor_PopulatesRuntimeAndLibraryVersions()
    {
        var page = new InfoPageViewModel(new AppUpdateService(new JsonSerializerService(), new InMemoryStateService()));

        Assert.IsFalse(string.IsNullOrWhiteSpace(page.CurrentAppVersion));
        Assert.IsFalse(string.IsNullOrWhiteSpace(page.MqttNetVersion));
        Assert.IsFalse(string.IsNullOrWhiteSpace(page.DotNetVersion));
        Assert.IsFalse(string.IsNullOrWhiteSpace(page.AvaloniaVersion));
        Assert.IsFalse(page.IsUpdateAvailable);
    }

    [TestMethod]
    public async Task UpdateCheckCompleted_UpdatesVersionStatusAndRaisesDialogRequestOnClick()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "body": "Changelog",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        var updateService = new AppUpdateService(
            new JsonSerializerService(),
            new InMemoryStateService(),
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json));

        var page = new InfoPageViewModel(updateService);
        var dialogRequestedCount = 0;
        page.ShowUpdateDialogRequested += (_, _) => dialogRequestedCount++;

        await updateService.CheckForUpdatesAsync();

        Assert.IsTrue(page.IsUpdateAvailable);
        Assert.AreEqual("2026.12.0", page.LatestAppVersion);

        page.HandleLatestVersionClicked();

        Assert.AreEqual(1, dialogRequestedCount);
    }

    [TestMethod]
    public void CategorySelection_SwitchesBetweenAboutResourcesAndLicenses()
    {
        var page = new InfoPageViewModel(new AppUpdateService(new JsonSerializerService(), new InMemoryStateService()));

        Assert.IsTrue(page.IsAboutSelected);
        Assert.IsFalse(page.IsResourcesSelected);
        Assert.IsFalse(page.IsLicensesSelected);

        page.SelectedCategoryIndex = InfoPageViewModel.ResourcesCategoryIndex;
        Assert.IsFalse(page.IsAboutSelected);
        Assert.IsTrue(page.IsResourcesSelected);

        page.SelectedCategoryIndex = InfoPageViewModel.LicensesCategoryIndex;
        Assert.IsFalse(page.IsResourcesSelected);
        Assert.IsTrue(page.IsLicensesSelected);
    }
}
