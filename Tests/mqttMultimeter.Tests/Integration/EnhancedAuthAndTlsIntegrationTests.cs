using System;
using System.IO;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.State;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Integration;

[TestClass]
public sealed class EnhancedAuthAndTlsIntegrationTests
{
    [TestMethod]
    public void MqttClientOptionsFactory_ScramSha256_RequiresMqtt5AndConfiguresHandlerWithoutPlaintextPassword()
    {
        var page = CreateConnectionPage(new InMemoryStateService(), new InMemorySecretStore());
        page.AddItem();
        var item = page.Items.SelectedItem!;
        item.AuthenticationOptions.UserName = "alice";
        item.AuthenticationOptions.Password = "plain-secret";
        item.AuthenticationOptions.SelectEnhancedAuthenticationMode(EnhancedAuthenticationMode.ScramSha256);

        // Default protocol version is 3.1.1 -> must fail with clear MQTT 5.0 message.
        Assert.ThrowsExactly<InvalidOperationException>(() => MqttClientOptionsFactory.BuildContext(item));

        // Switch to MQTT 5.0 -> builds SCRAM-SHA-256 handler and omits plaintext password from CONNECT.
        item.ServerOptions.SelectedProtocolVersion = item.ServerOptions.ProtocolVersions.First(p => p.Value == MqttProtocolVersion.V500);
        using var context = MqttClientOptionsFactory.BuildContext(item);

        Assert.AreEqual("SCRAM-SHA-256", context.Options.AuthenticationMethod);
        Assert.IsNotNull(context.Options.EnhancedAuthenticationHandler);
        Assert.IsNull(context.Options.Credentials);
        Assert.IsNotNull(context.Options.AuthenticationData);
        Assert.StartsWith("n,,n=alice,r=", Encoding.UTF8.GetString(context.Options.AuthenticationData));
    }

    [TestMethod]
    public void MqttClientOptionsFactory_TlsSniAlpnAndWebSocketAuthHeaders_ConfigureChannelOptionsCorrectly()
    {
        var page = CreateConnectionPage(new InMemoryStateService(), new InMemorySecretStore());
        page.AddItem();
        var item = page.Items.SelectedItem!;
        item.ServerOptions.SelectedTransport = item.ServerOptions.Transports.First(t => t.Value == Transport.WebSocket);
        item.ServerOptions.Host = "wss://broker.example.test/mqtt";
        item.ServerOptions.SelectedTlsVersion = item.ServerOptions.TlsVersions.First(t => t.Value == SslProtocols.Tls13);
        item.ServerOptions.SniTargetHost = "sni.override.test";
        item.ServerOptions.AlpnProtocols = "x-amzn-mqtt-ca, mqtt";
        item.ServerOptions.WebSocketSubProtocols = "mqtt, mqttv3.1";
        item.ServerOptions.AddWebSocketHeader("X-Tenant", "acme");

        item.AuthenticationOptions.OAuth2.SelectedGrantType =
            item.AuthenticationOptions.OAuth2.GrantTypes.First(g => g.Value == OAuth2GrantType.StaticToken);
        item.AuthenticationOptions.OAuth2.SelectedTokenTarget =
            item.AuthenticationOptions.OAuth2.TokenTargets.First(t => t.Value == OAuth2TokenTarget.WebSocketAuthorizationHeader);

        var snapshot = new OAuth2TokenSnapshot("jwt-bearer-123", "Bearer", DateTimeOffset.UtcNow, null, null, null);
        using var context = MqttClientOptionsFactory.BuildContext(item, snapshot);

        var wsOptions = (MqttClientWebSocketOptions)context.Options.ChannelOptions;
        Assert.AreEqual("sni.override.test", wsOptions.TlsOptions.TargetHost);
        Assert.HasCount(2, wsOptions.TlsOptions.ApplicationProtocols);
        Assert.AreEqual("acme", wsOptions.RequestHeaders["X-Tenant"]);
        Assert.AreEqual("Bearer jwt-bearer-123", wsOptions.RequestHeaders["Authorization"]);
        Assert.HasCount(2, wsOptions.SubProtocols);
    }

    [TestMethod]
    public async Task ExtendedAuthAndCertificateSecrets_PersistSecurelyAndAreRedactedOnExport()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();
        var exportService = new ConnectionExportService(serializer);
        var secretStore = new InMemorySecretStore();

        var state1 = StateService.CreateForDirectory(serializer, tempDir.Path);
        state1.Set(ConnectionPageState.Key, new ConnectionPageState());

        var page1 = new ConnectionPageViewModel(new FakeMqttClientService(), state1, exportService, secretStore);
        page1.AddItem();
        var conn = page1.Items.SelectedItem!;
        conn.Name = "Enterprise Broker";
        conn.ServerOptions.Host = "broker.enterprise.test";
        conn.ServerOptions.SniTargetHost = "sni.enterprise.test";
        conn.ServerOptions.AlpnProtocols = "mqtt";
        conn.ServerOptions.PinnedCertificateSha256 = new string('A', 64);

        conn.AuthenticationOptions.SelectEnhancedAuthenticationMode(EnhancedAuthenticationMode.KerberosGs2);
        conn.AuthenticationOptions.KerberosServicePrincipalName = "mqtt/broker.enterprise.test";
        conn.AuthenticationOptions.KerberosDomain = "CORP.TEST";
        conn.AuthenticationOptions.AuthorizationId = "device-admin";

        conn.AuthenticationOptions.OAuth2.SelectedGrantType =
            conn.AuthenticationOptions.OAuth2.GrantTypes.First(g => g.Value == OAuth2GrantType.ClientCredentials);
        conn.AuthenticationOptions.OAuth2.TokenEndpoint = "https://idp.enterprise.test/token";
        conn.AuthenticationOptions.OAuth2.ClientId = "mqtt-client";
        conn.AuthenticationOptions.OAuth2.ClientSecret = "top-secret-oauth-client-secret";
        conn.AuthenticationOptions.OAuth2.SaveClientSecret = true;

        var cert = conn.AuthenticationOptions.AddClientCertificate(ClientCertificateSourceType.PemInline);
        cert.DisplayName = "Primary mTLS Cert";
        cert.CertificatePem = "-----BEGIN CERTIFICATE-----\nCERTDATA\n-----END CERTIFICATE-----";
        cert.PrivateKeyPem = "-----BEGIN PRIVATE KEY-----\nTOP_SECRET_INLINE_PRIVATE_KEY\n-----END PRIVATE KEY-----";
        cert.Password = "inline-key-passphrase";
        cert.SavePassword = true;

        var ca = conn.AuthenticationOptions.AddCaCertificate(CaCertificateSourceType.InlinePem);
        ca.DisplayName = "Corp Root CA";
        ca.PemContent = "-----BEGIN CERTIFICATE-----\nROOTCA\n-----END CERTIFICATE-----";

        var wsHeader = conn.ServerOptions.AddWebSocketHeader("Authorization", "Bearer top-secret-ws-header", isSecret: true);
        wsHeader.SaveSecretValue = true;

        await state1.Write();

        // Verify plaintext JSON does NOT contain any secrets.
        var savedJson = await File.ReadAllTextAsync(Path.Combine(tempDir.Path, ConnectionPageState.Key + ".json"));
        Assert.DoesNotContain("top-secret-oauth-client-secret", savedJson);
        Assert.DoesNotContain("TOP_SECRET_INLINE_PRIVATE_KEY", savedJson);
        Assert.DoesNotContain("inline-key-passphrase", savedJson);
        Assert.DoesNotContain("top-secret-ws-header", savedJson);

        // Verify Export JSON also omits all secrets.
        using var exportStream = new MemoryStream();
        await page1.ExportItemAsync(conn, exportStream);
        var exportedJson = Encoding.UTF8.GetString(exportStream.ToArray());
        Assert.DoesNotContain("top-secret-oauth-client-secret", exportedJson);
        Assert.DoesNotContain("TOP_SECRET_INLINE_PRIVATE_KEY", exportedJson);
        Assert.DoesNotContain("inline-key-passphrase", exportedJson);
        Assert.DoesNotContain("top-secret-ws-header", exportedJson);

        // Reload in fresh instance -> all config & secrets restored!
        var state2 = StateService.CreateForDirectory(serializer, tempDir.Path);
        var page2 = new ConnectionPageViewModel(new FakeMqttClientService(), state2, exportService, secretStore);

        Assert.HasCount(1, page2.Items.Collection);
        var restored = page2.Items.Collection[0];
        Assert.AreEqual(EnhancedAuthenticationMode.KerberosGs2, restored.AuthenticationOptions.SelectedEnhancedAuthenticationMode.Value);
        Assert.AreEqual("mqtt/broker.enterprise.test", restored.AuthenticationOptions.KerberosServicePrincipalName);
        Assert.AreEqual("CORP.TEST", restored.AuthenticationOptions.KerberosDomain);
        Assert.AreEqual("device-admin", restored.AuthenticationOptions.AuthorizationId);
        Assert.AreEqual("sni.enterprise.test", restored.ServerOptions.SniTargetHost);
        Assert.AreEqual("mqtt", restored.ServerOptions.AlpnProtocols);
        Assert.AreEqual(new string('A', 64), restored.ServerOptions.PinnedCertificateSha256);
        Assert.AreEqual("top-secret-oauth-client-secret", restored.AuthenticationOptions.OAuth2.ClientSecret);
        Assert.HasCount(1, restored.AuthenticationOptions.ClientCertificates);
        Assert.AreEqual("inline-key-passphrase", restored.AuthenticationOptions.ClientCertificates[0].Password);
        Assert.Contains("TOP_SECRET_INLINE_PRIVATE_KEY", restored.AuthenticationOptions.ClientCertificates[0].PrivateKeyPem);
        Assert.HasCount(1, restored.AuthenticationOptions.CaCertificates);
        Assert.HasCount(1, restored.ServerOptions.WebSocketHeaders);
        Assert.AreEqual("Bearer top-secret-ws-header", restored.ServerOptions.WebSocketHeaders[0].Value);

        // Removing the client certificate deletes its secrets on next save!
        var certId = restored.AuthenticationOptions.ClientCertificates[0].Id;
        restored.AuthenticationOptions.RemoveClientCertificate(restored.AuthenticationOptions.ClientCertificates[0]);
        await state2.Write();
        Assert.IsNull(secretStore.GetSecret(ConnectionSecretKeys.ClientCertificatePassword(restored.Id, certId)));
        Assert.IsNull(secretStore.GetSecret(ConnectionSecretKeys.ClientCertificatePrivateKeyPem(restored.Id, certId)));
    }

    [TestMethod]
    public async Task UserProperties_ResolveEnvironmentVariablesAcrossConnectPublishSubscribeAndScripts()
    {
        const string envVarName = "MQTT_MULTIMETER_TEST_USERPROP_VAL";
        Environment.SetEnvironmentVariable(envVarName, "resolved-env-value");

        try
        {
            // 1. CONNECT user properties
            var page = CreateConnectionPage(new InMemoryStateService(), new InMemorySecretStore());
            page.AddItem();
            var connection = page.Items.SelectedItem!;
            connection.ServerOptions.SelectedProtocolVersion =
                connection.ServerOptions.ProtocolVersions.First(p => p.Value == MqttProtocolVersion.V500);
            connection.SessionOptions.UserProperties.Items.Clear();
            connection.SessionOptions.UserProperties.AddItem("x-connect-token", $"prefix-${{{envVarName}}}");

            using var buildContext = MqttClientOptionsFactory.BuildContext(connection);
            Assert.HasCount(1, buildContext.Options.UserProperties);
            Assert.AreEqual("prefix-resolved-env-value", buildContext.Options.UserProperties[0].ReadValueAsString());

            // 2. PUBLISH user properties
            var publishPage = new PublishPageViewModel(new FakeMqttClientService(), new InMemoryStateService());
            publishPage.AddItem();
            var publishItem = publishPage.Items.SelectedItem!;
            publishItem.Topic = "test/topic";
            publishItem.UserProperties.Items.Clear();
            publishItem.UserProperties.AddItem("x-pub-header", $"${{{envVarName}}}");

            var publishMessage = await MqttMessageMapper.BuildPublishMessageAsync(publishItem);
            Assert.HasCount(1, publishMessage.UserProperties);
            Assert.AreEqual("resolved-env-value", publishMessage.UserProperties[0].ReadValueAsString());

            // 3. SUBSCRIBE user properties
            var subscriptionsPage = new SubscriptionsPageViewModel(new FakeMqttClientService(), new InMemoryStateService());
            subscriptionsPage.AddItem();
            var subItem = subscriptionsPage.Items.SelectedItem!;
            subItem.Topic = "test/#";
            subItem.UserProperties.Items.Clear();
            subItem.UserProperties.AddItem("x-sub-header", $"sub-${{{envVarName}}}");

            var subOptions = MqttMessageMapper.BuildSubscribeOptions(subItem);
            Assert.HasCount(1, subOptions.UserProperties);
            Assert.AreEqual("sub-resolved-env-value", subOptions.UserProperties[0].ReadValueAsString());

            // 4. Scripting user properties
            var scriptMessage = new ScriptMqttMessage
            {
                Topic = "script/topic",
                UserProperties = new System.Collections.Generic.Dictionary<string, string>
                {
                    ["x-script-header"] = $"script-${{{envVarName}}}"
                }
            };
            var mappedScriptMsg = scriptMessage.ToApplicationMessage();
            Assert.HasCount(1, mappedScriptMsg.UserProperties);
            Assert.AreEqual("script-resolved-env-value", mappedScriptMsg.UserProperties[0].ReadValueAsString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(envVarName, null);
        }
    }

    static ConnectionPageViewModel CreateConnectionPage(IStateService stateService, ISecretStore secretStore)
    {
        stateService.Set(ConnectionPageState.Key, new ConnectionPageState());
        return new ConnectionPageViewModel(
            new FakeMqttClientService(),
            stateService,
            new ConnectionExportService(new JsonSerializerService()),
            secretStore);
    }
}
