using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Connection.Export;

[TestClass]
public sealed class ConnectionExportServiceExportTests
{
    static ConnectionItemViewModel CreateItem(string name, string host)
    {
        var page = new ConnectionPageViewModel(
            new FakeMqttClientService(),
            new InMemoryStateService(),
            new ConnectionExportService(new JsonSerializerService()));

        return new ConnectionItemViewModel(page)
        {
            Name = name,
            ServerOptions = { Host = host, Port = 8883 },
            AuthenticationOptions =
            {
                UserName = "alice",
                Password = "broker-password-secret",
                AuthenticationMethod = "SCRAM-SHA-256",
                AuthenticationData = "auth-data-secret",
                CertificatePath = "/certs/client.pfx",
                CertificatePassword = "cert-password-secret",
                SaveCertificatePassword = true
            }
        };
    }

    [TestMethod]
    public async Task ExportAsync_SingleItem_OmitsPasswordsAndAuthenticationData()
    {
        var serializer = new JsonSerializerService();
        var service = new ConnectionExportService(serializer);
        var item = CreateItem("Staging", "staging.example.org");

        using var stream = new MemoryStream();
        await service.ExportAsync(item, stream);

        var json = Encoding.UTF8.GetString(stream.ToArray());
        Assert.DoesNotContain("broker-password-secret", json);
        Assert.DoesNotContain("auth-data-secret", json);
        Assert.DoesNotContain("cert-password-secret", json);

        var exported = serializer.Deserialize<ConnectionPageState>(json);
        Assert.IsNotNull(exported);
        Assert.HasCount(1, exported.Connections);
        Assert.AreEqual("Staging", exported.Connections[0].Name);
        Assert.AreEqual("staging.example.org", exported.Connections[0].Host);
        Assert.IsNull(exported.Connections[0].CertificatePassword);
    }

    [TestMethod]
    public async Task ExportAsync_MultipleItems_TruncatesExistingStreamContent()
    {
        var service = new ConnectionExportService(new JsonSerializerService());
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('X', 2048)));
        stream.Position = 0;

        await service.ExportAsync([CreateItem("A", "a.local"), CreateItem("B", "b.local")], stream);

        stream.Position = 0;
        var imported = await service.ImportAsync(stream);
        Assert.HasCount(2, imported.Connections);
    }

    [TestMethod]
    [DataRow("My Broker", "My Broker.json")]
    [DataRow("   ", "connection.json")]
    [DataRow(null, "connection.json")]
    public void CreateSuggestedFileName_ReturnsValidJsonFileName(string? name, string expected)
    {
        Assert.AreEqual(expected, ConnectionExportService.CreateSuggestedFileName(name));
    }
}
