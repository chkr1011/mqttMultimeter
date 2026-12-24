using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;

namespace mqttMultimeter.Tests.Pages.Connection;

[TestClass]
public sealed class SessionOptionsViewModelTests
{
    [TestMethod]
    public void Constructor_InitializesGeneratedClientIdAndDefaults()
    {
        var options = new SessionOptionsViewModel();

        Assert.IsTrue(SessionOptionsViewModel.IsGeneratedClientId(options.ClientId));
        Assert.AreEqual(10, options.KeepAliveInterval);
        Assert.IsTrue(options.CleanSession);
        Assert.AreEqual(string.Empty, options.UserName);
        Assert.AreEqual(string.Empty, options.Password);
    }

    [TestMethod]
    [DataRow("custom-client", false)]
    [DataRow("mqttMultimeter-not-a-guid", false)]
    [DataRow("", false)]
    public void IsGeneratedClientId_RejectsNonGeneratedIds(string clientId, bool expected)
    {
        Assert.AreEqual(expected, SessionOptionsViewModel.IsGeneratedClientId(clientId));
    }

    [TestMethod]
    public void IsGeneratedClientId_RecognizesGeneratedPrefixWithGuid()
    {
        var generated = "mqttMultimeter-" + Guid.NewGuid();

        Assert.IsTrue(SessionOptionsViewModel.IsGeneratedClientId(generated));
    }
}
