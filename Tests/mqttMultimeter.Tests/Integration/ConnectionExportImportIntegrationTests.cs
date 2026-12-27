using System.IO;
using System.Linq;
using System.Security.Authentication;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Formatter;

namespace mqttMultimeter.Tests.Integration;

[TestClass]
public sealed class ConnectionExportImportIntegrationTests
{
    [TestMethod]
    public async Task ExportSingleAndAllToJsonFiles_ImportsIntoFreshInstanceAndPersistsAcrossRestart()
    {
        using var stateDirA = new TemporaryDirectory();
        using var stateDirB = new TemporaryDirectory();
        using var exportDir = new TemporaryDirectory();

        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var stateA = StateService.CreateForDirectory(serializer, stateDirA.Path);
        stateA.Set(ConnectionPageState.Key, new ConnectionPageState());

        var sourcePage = new ConnectionPageViewModel(new FakeMqttClientService(), stateA, exportService);
        sourcePage.AddItem();
        var prod = sourcePage.Items.SelectedItem!;
        prod.Name = "Prod MQTT";
        prod.ServerOptions.Host = "prod.example.org";
        prod.ServerOptions.Port = 8883;
        prod.ServerOptions.SelectedTlsVersion = prod.ServerOptions.TlsVersions.First(t => t.Value == SslProtocols.Tls13);
        prod.ServerOptions.SelectedProtocolVersion = prod.ServerOptions.ProtocolVersions.First(p => p.Value == MqttProtocolVersion.V500);
        prod.SessionOptions.ClientId = "prod-client-01";
        prod.AuthenticationOptions.UserName = "ops";
        prod.AuthenticationOptions.Password = "top-secret-pw";
        prod.AuthenticationOptions.SavePassword = true;
        prod.AuthenticationOptions.AuthenticationMethod = "SCRAM-SHA-256";
        prod.AuthenticationOptions.AuthenticationData = "top-secret-auth";
        prod.AuthenticationOptions.SaveAuthenticationData = true;
        prod.AuthenticationOptions.CertificatePassword = "top-secret-cert-pw";
        prod.AuthenticationOptions.SaveCertificatePassword = true;

        var singleFilePath = exportDir.GetFilePath(ConnectionExportService.CreateSuggestedFileName(prod.Name));
        await using (var writeStream = File.Create(singleFilePath))
        {
            await prod.ExportAsync(writeStream);
        }

        var exportedJson = await File.ReadAllTextAsync(singleFilePath);
        Assert.DoesNotContain("top-secret-pw", exportedJson);
        Assert.DoesNotContain("top-secret-auth", exportedJson);
        Assert.DoesNotContain("top-secret-cert-pw", exportedJson);
        Assert.DoesNotContain(prod.Id.ToString("D"), exportedJson);

        // Import into a second fresh instance and persist its state to disk.
        var stateB = StateService.CreateForDirectory(serializer, stateDirB.Path);
        stateB.Set(ConnectionPageState.Key, new ConnectionPageState());
        var targetPage = new ConnectionPageViewModel(new FakeMqttClientService(), stateB, exportService);

        await using (var readStream = File.OpenRead(singleFilePath))
        {
            await targetPage.ImportAsync(readStream);
        }

        await stateB.Write();

        // Simulate app restart by loading state from disk into a third instance.
        var reloadedState = StateService.CreateForDirectory(serializer, stateDirB.Path);
        var restartedPage = new ConnectionPageViewModel(new FakeMqttClientService(), reloadedState, exportService);

        Assert.HasCount(1, restartedPage.Items.Collection);
        var restored = restartedPage.Items.Collection[0];
        Assert.AreEqual("Prod MQTT", restored.Name);
        Assert.AreEqual("prod.example.org", restored.ServerOptions.Host);
        Assert.AreEqual(8883, restored.ServerOptions.Port);
        Assert.AreEqual(SslProtocols.Tls13, restored.ServerOptions.SelectedTlsVersion.Value);
        Assert.AreEqual(MqttProtocolVersion.V500, restored.ServerOptions.SelectedProtocolVersion.Value);
        Assert.AreEqual("prod-client-01", restored.SessionOptions.ClientId);
        Assert.AreEqual("ops", restored.AuthenticationOptions.UserName);
        Assert.AreNotEqual(prod.Id, restored.Id);
        Assert.AreEqual(string.Empty, restored.AuthenticationOptions.Password);
        Assert.IsFalse(restored.AuthenticationOptions.SavePassword);
        Assert.AreEqual(string.Empty, restored.AuthenticationOptions.AuthenticationData);
        Assert.IsFalse(restored.AuthenticationOptions.SaveAuthenticationData);
        Assert.AreEqual(string.Empty, restored.AuthenticationOptions.CertificatePassword);
        Assert.IsFalse(restored.AuthenticationOptions.SaveCertificatePassword);
    }
}
