using System.Threading.Tasks;
using Avalonia.Styling;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.Theme;

[TestClass]
public sealed class ThemeServiceTests
{
    [TestMethod]
    public void Constructor_DefaultsToDarkTheme_WhenStateIsMissing()
    {
        var stateService = new InMemoryStateService();

        var service = new ThemeService(stateService);

        Assert.AreEqual(ThemeVariant.Dark, service.CurrentTheme);
        Assert.IsTrue(service.IsDarkTheme);
    }

    [TestMethod]
    public void Constructor_RestoresLightTheme_FromState()
    {
        var stateService = new InMemoryStateService();
        stateService.Set(ThemeState.Key, new ThemeState { Variant = "Light" });

        var service = new ThemeService(stateService);

        Assert.AreEqual(ThemeVariant.Light, service.CurrentTheme);
        Assert.IsFalse(service.IsDarkTheme);
    }

    [TestMethod]
    public async Task ToggleTheme_SwitchesVariantAndRaisesEventAndPersistsOnWrite()
    {
        var stateService = new InMemoryStateService();
        var service = new ThemeService(stateService);
        var changedCount = 0;
        service.ThemeChanged += (_, _) => changedCount++;

        service.ToggleTheme();
        service.SetTheme(ThemeVariant.Light); // No-op, should not raise again.

        Assert.AreEqual(ThemeVariant.Light, service.CurrentTheme);
        Assert.AreEqual(1, changedCount);

        await stateService.Write();
        Assert.IsTrue(stateService.TryGet<ThemeState>(ThemeState.Key, out var saved));
        Assert.AreEqual("Light", saved?.Variant);
    }
}
