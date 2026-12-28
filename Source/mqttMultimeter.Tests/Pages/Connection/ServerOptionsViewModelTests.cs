using System.Security.Authentication;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using MQTTnet.Formatter;

namespace mqttMultimeter.Tests.Pages.Connection;

[TestClass]
public sealed class ServerOptionsViewModelTests
{
    [TestMethod]
    public void Constructor_SetsExpectedDefaults()
    {
        var options = new ServerOptionsViewModel();

        Assert.AreEqual("localhost", options.Host);
        Assert.AreEqual(1883, options.Port);
        Assert.AreEqual(10, options.CommunicationTimeout);
        Assert.AreEqual(Transport.Tcp, options.SelectedTransport.Value);
        Assert.AreEqual(SslProtocols.None, options.SelectedTlsVersion.Value);
        Assert.AreEqual(MqttProtocolVersion.V311, options.SelectedProtocolVersion.Value);
    }

    [TestMethod]
    public void Transports_ConfiguresTcpAndWebSocketMetadata()
    {
        var options = new ServerOptionsViewModel();

        Assert.HasCount(2, options.Transports);
        Assert.IsTrue(options.Transports[0].IsPortAvailable);
        Assert.AreEqual("Host", options.Transports[0].HostDisplayValue);
        Assert.IsFalse(options.Transports[1].IsPortAvailable);
        Assert.AreEqual("URI", options.Transports[1].HostDisplayValue);
    }
}
