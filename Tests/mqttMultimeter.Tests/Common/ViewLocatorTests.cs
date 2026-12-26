using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Tests.TestInfrastructure;
using ViewLocator = mqttMultimeter.Common.ViewLocator;

namespace mqttMultimeter.Tests.Common;

[TestClass]
public sealed class ViewLocatorTests
{
    [TestMethod]
    public void Build_LogSettings_ReturnsTheirView()
    {
        using var applicationLog = new TemporaryApplicationLog();
        var viewModel = new LogSettingsViewModel(applicationLog.Log, new InMemoryStateService());

        var view = new ViewLocator().Build(viewModel);

        Assert.IsInstanceOfType<LogSettingsView>(view);
        Assert.AreSame(viewModel, view.DataContext);
    }
}
