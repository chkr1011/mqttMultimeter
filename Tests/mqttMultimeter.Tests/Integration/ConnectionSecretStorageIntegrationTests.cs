using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.State;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Integration;

[TestClass]
public sealed class ConnectionSecretStorageIntegrationTests
{
    [TestMethod]
    public async Task SavedSecrets_PersistInSecretStoreWithoutWritingPlaintextToJson()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore();

        var state1 = StateService.CreateForDirectory(serializer, tempDir.Path);
        state1.Set(ConnectionPageState.Key, new ConnectionPageState());

        var page1 = new ConnectionPageViewModel(new FakeMqttClientService(), state1, exportService, secretStore);
        page1.AddItem();
        var connection = page1.Items.SelectedItem!;
        var originalId = connection.Id;
        connection.Name = "Production Broker";
        connection.ServerOptions.Host = "broker.example.org";
        connection.AuthenticationOptions.Password = "broker-secret-pw";
        connection.AuthenticationOptions.SavePassword = true;
        connection.AuthenticationOptions.AuthenticationMethod = "SCRAM-SHA-256";
        connection.AuthenticationOptions.AuthenticationData = "c2VjcmV0LWF1dGgtZGF0YQ==";
        connection.AuthenticationOptions.SaveAuthenticationData = true;
        connection.AuthenticationOptions.CertificatePassword = "cert-secret-pw";
        connection.AuthenticationOptions.SaveCertificatePassword = true;

        await state1.Write();

        var stateJson = await File.ReadAllTextAsync(Path.Combine(tempDir.Path, ConnectionPageState.Key + ".json"));
        Assert.DoesNotContain("broker-secret-pw", stateJson);
        Assert.DoesNotContain("c2VjcmV0LWF1dGgtZGF0YQ==", stateJson);
        Assert.DoesNotContain("cert-secret-pw", stateJson);
        Assert.Contains(originalId.ToString("D"), stateJson);

        Assert.AreEqual("broker-secret-pw", secretStore.GetSecret(ConnectionSecretKeys.Password(originalId)));
        Assert.AreEqual("c2VjcmV0LWF1dGgtZGF0YQ==", secretStore.GetSecret(ConnectionSecretKeys.AuthenticationData(originalId)));
        Assert.AreEqual("cert-secret-pw", secretStore.GetSecret(ConnectionSecretKeys.CertificatePassword(originalId)));

        // Reload in a fresh instance and verify all secrets and the connection ID are restored.
        var state2 = StateService.CreateForDirectory(serializer, tempDir.Path);
        var page2 = new ConnectionPageViewModel(new FakeMqttClientService(), state2, exportService, secretStore);

        Assert.HasCount(1, page2.Items.Collection);
        var restored = page2.Items.Collection[0];
        Assert.AreEqual(originalId, restored.Id);
        Assert.AreEqual("broker-secret-pw", restored.AuthenticationOptions.Password);
        Assert.IsTrue(restored.AuthenticationOptions.SavePassword);
        Assert.AreEqual("c2VjcmV0LWF1dGgtZGF0YQ==", restored.AuthenticationOptions.AuthenticationData);
        Assert.IsTrue(restored.AuthenticationOptions.SaveAuthenticationData);
        Assert.AreEqual("cert-secret-pw", restored.AuthenticationOptions.CertificatePassword);
        Assert.IsTrue(restored.AuthenticationOptions.SaveCertificatePassword);
    }

    [TestMethod]
    public async Task UncheckingSaveFlagAndRemovingConnection_DeletesSecretsFromStore()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore();

        var state = StateService.CreateForDirectory(serializer, tempDir.Path);
        state.Set(ConnectionPageState.Key, new ConnectionPageState());

        var page = new ConnectionPageViewModel(new FakeMqttClientService(), state, exportService, secretStore);
        page.AddItem();
        var connection = page.Items.SelectedItem!;
        var id = connection.Id;
        connection.AuthenticationOptions.Password = "pw-1";
        connection.AuthenticationOptions.SavePassword = true;
        connection.AuthenticationOptions.AuthenticationData = "YXV0aC0x";
        connection.AuthenticationOptions.SaveAuthenticationData = true;
        connection.AuthenticationOptions.CertificatePassword = "cert-1";
        connection.AuthenticationOptions.SaveCertificatePassword = true;

        await state.Write();
        Assert.HasCount(3, secretStore.Secrets);

        // Uncheck SavePassword -> only password should be removed on save.
        connection.AuthenticationOptions.SavePassword = false;
        await state.Write();

        Assert.IsNull(secretStore.GetSecret(ConnectionSecretKeys.Password(id)));
        Assert.AreEqual("YXV0aC0x", secretStore.GetSecret(ConnectionSecretKeys.AuthenticationData(id)));
        Assert.AreEqual("cert-1", secretStore.GetSecret(ConnectionSecretKeys.CertificatePassword(id)));

        // Remove the connection -> all remaining secrets for this connection should be removed on save.
        page.Items.RemoveItem(connection);
        await state.Write();

        Assert.IsEmpty(secretStore.Secrets);
    }

    [TestMethod]
    public async Task LegacyPlaintextCertificatePassword_MigratesToSecretStoreAndIsRemovedFromJson()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore();

        // Simulate legacy Connections.json without Id and with plaintext CertificatePassword.
        var legacyJson = """
            {
              "Connections": [
                {
                  "Name": "Legacy Broker",
                  "Host": "legacy.example.org",
                  "Port": 8883,
                  "CertificatePath": "/path/to/client.pfx",
                  "CertificatePassword": "legacy-plaintext-cert-pw"
                }
              ]
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(tempDir.Path, ConnectionPageState.Key + ".json"), legacyJson);

        var state = StateService.CreateForDirectory(serializer, tempDir.Path);
        var page = new ConnectionPageViewModel(new FakeMqttClientService(), state, exportService, secretStore);

        Assert.HasCount(1, page.Items.Collection);
        var migrated = page.Items.Collection[0];
        Assert.AreNotEqual(Guid.Empty, migrated.Id);
        Assert.AreEqual("legacy-plaintext-cert-pw", migrated.AuthenticationOptions.CertificatePassword);
        Assert.IsTrue(migrated.AuthenticationOptions.SaveCertificatePassword);
        Assert.AreEqual("legacy-plaintext-cert-pw", secretStore.GetSecret(ConnectionSecretKeys.CertificatePassword(migrated.Id)));

        await state.Write();

        var rewrittenJson = await File.ReadAllTextAsync(Path.Combine(tempDir.Path, ConnectionPageState.Key + ".json"));
        Assert.DoesNotContain("legacy-plaintext-cert-pw", rewrittenJson);
        Assert.Contains(migrated.Id.ToString("D"), rewrittenJson);
    }

    [TestMethod]
    public async Task EnvironmentVariableReference_IsPreservedInSecretStoreAcrossRestart()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore();

        var state1 = StateService.CreateForDirectory(serializer, tempDir.Path);
        state1.Set(ConnectionPageState.Key, new ConnectionPageState());

        var page1 = new ConnectionPageViewModel(new FakeMqttClientService(), state1, exportService, secretStore);
        page1.AddItem();
        var connection = page1.Items.SelectedItem!;
        connection.AuthenticationOptions.Password = "${MQTT_BROKER_PASSWORD}";
        connection.AuthenticationOptions.SavePassword = true;

        await state1.Write();

        var state2 = StateService.CreateForDirectory(serializer, tempDir.Path);
        var page2 = new ConnectionPageViewModel(new FakeMqttClientService(), state2, exportService, secretStore);

        Assert.AreEqual("${MQTT_BROKER_PASSWORD}", page2.Items.Collection[0].AuthenticationOptions.Password);
        Assert.IsTrue(page2.Items.Collection[0].AuthenticationOptions.SavePassword);
    }

    [TestMethod]
    public async Task UnavailableSecretStore_ExposesStatusAndDoesNotThrow()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore(isAvailable: false, unavailableReason: "Keyring not installed");

        var state = StateService.CreateForDirectory(serializer, tempDir.Path);
        state.Set(ConnectionPageState.Key, new ConnectionPageState());

        var page = new ConnectionPageViewModel(new FakeMqttClientService(), state, exportService, secretStore);
        Assert.IsFalse(page.IsSecretStoreAvailable);
        Assert.AreEqual("Keyring not installed", page.SecretStoreUnavailableReason);

        page.AddItem();
        page.Items.SelectedItem!.AuthenticationOptions.Password = "pw";
        await state.Write();
    }
}
