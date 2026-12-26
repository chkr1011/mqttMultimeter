using System.Linq;
using System.Security.Authentication;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Formatter;

namespace mqttMultimeter.Tests.Pages.Connection.State;

[TestClass]
public sealed class ConnectionPageStateFactoryTests
{
    static ConnectionItemViewModel CreateConfiguredItem()
    {
        var page = new ConnectionPageViewModel(
            new FakeMqttClientService(),
            new InMemoryStateService(),
            new ConnectionExportService(new JsonSerializerService()));

        var item = new ConnectionItemViewModel(page)
        {
            Name = "Production Broker",
            ServerOptions =
            {
                Host = "mqtt.example.org",
                Port = 8883,
                IgnoreCertificateErrors = true
            },
            SessionOptions =
            {
                ClientId = "fixed-client-id",
                KeepAliveInterval = 30
            },
            AuthenticationOptions =
            {
                UserName = "device-user",
                Password = "super-secret-password",
                SavePassword = true,
                AuthenticationMethod = "SCRAM-SHA-256",
                AuthenticationData = "secret-auth-data",
                SaveAuthenticationData = true,
                CertificatePath = "/certs/client.pfx",
                CertificatePassword = "cert-secret-password",
                SaveCertificatePassword = true
            },
            MessageProcessingOptions =
            {
                MaxUiItems = 2500,
                DropMessagesOnOverload = false
            }
        };

        item.ServerOptions.SelectedTransport = item.ServerOptions.Transports.First(t => t.Value == Transport.WebSocket);
        item.ServerOptions.SelectedTlsVersion = item.ServerOptions.TlsVersions.First(t => t.Value == SslProtocols.Tls13);
        item.ServerOptions.SelectedProtocolVersion = item.ServerOptions.ProtocolVersions.First(p => p.Value == MqttProtocolVersion.V500);

        return item;
    }

    [TestMethod]
    public void Create_MapsAllPersistedFieldsAndSecretFlagsWithoutPlaintextSecrets_WhenIncludeSecretsIsTrue()
    {
        var item = CreateConfiguredItem();

        var state = ConnectionPageStateFactory.Create(item, includeSecrets: true);

        Assert.AreEqual(item.Id, state.Id);
        Assert.AreEqual("Production Broker", state.Name);
        Assert.AreEqual("mqtt.example.org", state.Host);
        Assert.AreEqual(8883, state.Port);
        Assert.AreEqual("fixed-client-id", state.ClientId);
        Assert.AreEqual("device-user", state.UserName);
        Assert.AreEqual("SCRAM-SHA-256", state.AuthenticationMethod);
        Assert.AreEqual(30, state.KeepAliveInterval);
        Assert.AreEqual(Transport.WebSocket, state.Transport);
        Assert.AreEqual(SslProtocols.Tls13, state.TlsVersion);
        Assert.AreEqual(MqttProtocolVersion.V500, state.ProtocolVersion);
        Assert.IsTrue(state.IgnoreCertificateErrors);
        Assert.AreEqual("/certs/client.pfx", state.CertificatePath);
        Assert.IsNull(state.CertificatePassword);
        Assert.IsTrue(state.SavePassword);
        Assert.IsTrue(state.SaveAuthenticationData);
        Assert.IsTrue(state.SaveCertificatePassword);
        Assert.AreEqual(2500, state.MaxUiItems);
        Assert.IsFalse(state.DropMessagesOnOverload);
    }

    [TestMethod]
    public void Create_ExcludesIdAndSecretFlags_WhenIncludeSecretsIsFalse()
    {
        var item = CreateConfiguredItem();

        var state = ConnectionPageStateFactory.Create(item, includeSecrets: false);

        Assert.IsNull(state.Id);
        Assert.IsNull(state.CertificatePassword);
        Assert.IsFalse(state.SavePassword);
        Assert.IsFalse(state.SaveAuthenticationData);
        Assert.IsFalse(state.SaveCertificatePassword);
        Assert.AreEqual("Production Broker", state.Name);
        Assert.AreEqual("SCRAM-SHA-256", state.AuthenticationMethod);
    }
}
