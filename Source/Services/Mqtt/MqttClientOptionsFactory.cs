using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Services.Secrets;
using MQTTnet;

namespace mqttMultimeter.Services.Mqtt;

internal static class MqttClientOptionsFactory
{
    // The MQTTnet default (8 KB) also sets the size of the socket receive buffer. That limits the
    // download to a few KB per round trip, which is too slow for a busy broker on the internet.
    const int TcpBufferSize = 1024 * 1024;

    public static MqttClientOptions Build(ConnectionItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var resolvedPassword = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.Password);

        var builder = new MqttClientOptionsBuilder()
            .WithTimeout(TimeSpan.FromSeconds(item.ServerOptions.CommunicationTimeout))
            .WithProtocolVersion(item.ServerOptions.SelectedProtocolVersion.Value)
            .WithClientId(item.SessionOptions.ClientId)
            .WithCleanSession(item.SessionOptions.CleanSession)
            .WithCredentials(item.AuthenticationOptions.UserName, resolvedPassword)
            .WithRequestProblemInformation(item.SessionOptions.RequestProblemInformation)
            .WithRequestResponseInformation(item.SessionOptions.RequestResponseInformation)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(item.SessionOptions.KeepAliveInterval))
            .WithReceiveMaximum(item.ServerOptions.ReceiveMaximum)
            .WithoutPacketFragmentation();

        if (item.SessionOptions.SessionExpiryInterval > 0)
        {
            builder.WithSessionExpiryInterval((uint)item.SessionOptions.SessionExpiryInterval);
        }

        if (!string.IsNullOrEmpty(item.AuthenticationOptions.AuthenticationMethod))
        {
            var resolvedAuthenticationData = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.AuthenticationData);
            builder.WithEnhancedAuthentication(
                item.AuthenticationOptions.AuthenticationMethod,
                Convert.FromBase64String(resolvedAuthenticationData));
        }

        if (item.ServerOptions.SelectedTransport.Value == Transport.Tcp)
        {
            builder.WithTcpServer(item.ServerOptions.Host, item.ServerOptions.Port);
            builder.WithTcpServer(o => o.BufferSize = TcpBufferSize);
        }
        else
        {
            builder.WithWebSocketServer(o => o.WithUri(item.ServerOptions.Host));
        }

        SetupTls(item, builder);
        SetupUserProperties(item, builder);

        return builder.Build();
    }

    static void SetupTls(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        if (source.ServerOptions.SelectedTlsVersion.Value == SslProtocols.None)
        {
            return;
        }

        target.WithTlsOptions(o =>
        {
            o.UseTls();
            o.WithSslProtocols(source.ServerOptions.SelectedTlsVersion.Value);
            o.WithIgnoreCertificateChainErrors(source.ServerOptions.IgnoreCertificateErrors);
            o.WithIgnoreCertificateRevocationErrors(source.ServerOptions.IgnoreCertificateErrors);

            if (source.ServerOptions.IgnoreCertificateErrors)
            {
                o.WithCertificateValidationHandler(_ => true);
                o.WithAllowUntrustedCertificates();
                o.WithIgnoreCertificateChainErrors();
                o.WithIgnoreCertificateRevocationErrors();
            }

            if (!string.IsNullOrEmpty(source.AuthenticationOptions.CertificatePath))
            {
                var certificates = new X509Certificate2Collection();
                var resolvedCertificatePassword = EnvironmentVariableResolver.Resolve(source.AuthenticationOptions.CertificatePassword);

                var certificate = string.IsNullOrEmpty(resolvedCertificatePassword)
                    ? X509CertificateLoader.LoadCertificateFromFile(source.AuthenticationOptions.CertificatePath)
                    : X509CertificateLoader.LoadPkcs12FromFile(source.AuthenticationOptions.CertificatePath, resolvedCertificatePassword);

                certificates.Add(certificate);
                o.WithClientCertificates(certificates);
                o.WithApplicationProtocols([new SslApplicationProtocol("mqtt")]);
            }
        });
    }

    static void SetupUserProperties(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        foreach (var userProperty in source.SessionOptions.UserProperties.Items)
        {
            if (string.IsNullOrEmpty(userProperty.Name))
            {
                continue;
            }

            target.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(userProperty.Value));
        }
    }
}
