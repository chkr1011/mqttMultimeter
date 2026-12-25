using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Settings;

[TestClass]
public sealed class SettingsPageViewModelTests : IDisposable
{
    readonly TemporaryApplicationLog _applicationLog = new();

    public void Dispose()
    {
        _applicationLog.Dispose();
    }

    [TestMethod]
    public void CategorySelection_SwitchesBetweenTheCategories()
    {
        var state = new InMemoryStateService();
        var viewModel = new SettingsPageViewModel(
            new ThemeService(state),
            new AppUpdateService(new JsonSerializerService(), state),
            new LogSettingsViewModel(_applicationLog.Log, state));

        Assert.IsTrue(viewModel.IsAppearanceSelected);
        Assert.IsFalse(viewModel.IsUpdatesSelected);

        viewModel.SelectedCategoryIndex = SettingsPageViewModel.UpdatesCategoryIndex;

        Assert.IsFalse(viewModel.IsAppearanceSelected);
        Assert.IsTrue(viewModel.IsUpdatesSelected);
        Assert.IsFalse(viewModel.IsLogSelected);

        viewModel.SelectedCategoryIndex = SettingsPageViewModel.LogCategoryIndex;

        Assert.IsFalse(viewModel.IsUpdatesSelected);
        Assert.IsTrue(viewModel.IsLogSelected);
    }

    [TestMethod]
    public void ThemeSelection_SynchronizesWithThemeService()
    {
        var state = new InMemoryStateService();
        var themeService = new ThemeService(state);
        var viewModel = new SettingsPageViewModel(
            themeService,
            new AppUpdateService(new JsonSerializerService(), state),
            new LogSettingsViewModel(_applicationLog.Log, state));

        Assert.IsTrue(viewModel.IsDarkTheme);
        Assert.IsFalse(viewModel.IsLightTheme);

        viewModel.IsLightTheme = true;

        Assert.IsFalse(themeService.IsDarkTheme);
        Assert.IsFalse(viewModel.IsDarkTheme);
        Assert.IsTrue(viewModel.IsLightTheme);
    }

    [TestMethod]
    public async Task AutoUpdateToggleAndManualCheck_UpdatesServiceAndRaisesDialogRequest()
    {
        const string json = """
                            [
                              {
                                "tag_name": "v2026.12.0",
                                "body": "* Release notes",
                                "draft": false,
                                "prerelease": false
                              }
                            ]
                            """;

        var state = new InMemoryStateService();
        var updateService = new AppUpdateService(
            new JsonSerializerService(),
            state,
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult(json));

        var viewModel = new SettingsPageViewModel(new ThemeService(state), updateService, new LogSettingsViewModel(_applicationLog.Log, state));
        var dialogRequests = 0;
        viewModel.ShowUpdateDialogRequested += (_, _) => dialogRequests++;

        Assert.IsTrue(viewModel.CheckForUpdatesOnStartup);

        viewModel.CheckForUpdatesOnStartup = false;
        Assert.IsFalse(updateService.IsAutomaticUpdateCheckEnabled);
        Assert.AreEqual("Automatic update checks are disabled.", viewModel.UpdateStatusText);

        await viewModel.CheckForUpdatesAsync();
        Assert.IsTrue(viewModel.IsUpdateAvailable);
        Assert.AreEqual("Update available (v2026.12.0).", viewModel.UpdateStatusText);

        viewModel.OpenUpdateDialogCommand.Execute().Subscribe();
        Assert.AreEqual(1, dialogRequests);
    }

    [TestMethod]
    public void ExternallyDisabledUpdateCheck_HidesAutoUpdateToggleWithoutNotice()
    {
        var state = new InMemoryStateService();
        var updateService = new AppUpdateService(
            new JsonSerializerService(),
            state,
            new Version(1, 10, 0, 318),
            "1.10.0.318",
            _ => Task.FromResult("[]"),
            isUpdateCheckExternallyDisabled: true);

        var viewModel = new SettingsPageViewModel(new ThemeService(state), updateService, new LogSettingsViewModel(_applicationLog.Log, state));

        Assert.IsFalse(viewModel.IsAutomaticUpdateCheckVisible);
        Assert.IsFalse(viewModel.CheckForUpdatesOnStartup);
        Assert.IsFalse(viewModel.HasUpdateStatus);
        Assert.AreEqual(string.Empty, viewModel.UpdateStatusText);
    }
}
