using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using mqttMultimeter.Services.Secrets;
using MQTTnet;
using MQTTnet.Formatter;

namespace mqttMultimeter.Services.Mqtt;

public sealed class MqttClientBuildContext : IDisposable
{
    public required MqttClientOptions Options { get; init; }

    public IEnhancedAuthSession? AuthSession { get; init; }

    public LoadedTlsCertificates? LoadedCertificates { get; init; }

    public OAuth2TokenSnapshot? AcquiredToken { get; init; }

    public EnhancedAuthenticationMode EffectiveAuthMode { get; init; }

    public void Dispose()
    {
        AuthSession?.Dispose();
        LoadedCertificates?.Dispose();
    }
}

internal static class MqttClientOptionsFactory
{
    // The MQTTnet default (8 KB) also sets the size of the socket receive buffer. That limits the
    // download to a few KB per round trip, which is too slow for a busy broker on the internet.
    const int TcpBufferSize = 1024 * 1024;

    public static MqttClientOptions Build(ConnectionItemViewModel item)
    {
        var context = BuildContext(item, oauthToken: null);
        return context.Options;
    }

    public static MqttClientBuildContext BuildContext(
        ConnectionItemViewModel item,
        OAuth2TokenSnapshot? oauthToken = null,
        Func<KerberosAuthOptions, ProtectionLevel, INegotiateAuthContext>? kerberosContextFactory = null)
    {
        ArgumentNullException.ThrowIfNull(item);

        var auth = item.AuthenticationOptions;
        var server = item.ServerOptions;
        var resolvedPassword = EnvironmentVariableResolver.Resolve(auth.Password);

        // Apply OAuth2/JWT token if target is MQTT Password.
        var effectivePassword = resolvedPassword;
        if (oauthToken is not null && auth.OAuth2.SelectedTokenTarget.Value == OAuth2TokenTarget.MqttPassword)
        {
            effectivePassword = oauthToken.AccessToken;
        }

        var builder = new MqttClientOptionsBuilder()
            .WithTimeout(TimeSpan.FromSeconds(server.CommunicationTimeout))
            .WithProtocolVersion(server.SelectedProtocolVersion.Value)
            .WithClientId(item.SessionOptions.ClientId)
            .WithCleanSession(item.SessionOptions.CleanSession)
            .WithRequestProblemInformation(item.SessionOptions.RequestProblemInformation)
            .WithRequestResponseInformation(item.SessionOptions.RequestResponseInformation)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(item.SessionOptions.KeepAliveInterval))
            .WithReceiveMaximum(server.ReceiveMaximum)
            .WithoutPacketFragmentation();

        var effectiveAuthMode = DetermineEffectiveEnhancedAuthMode(auth, oauthToken);

        // Avoid sending plaintext credentials alongside challenge-response / Kerberos / SASL EXTERNAL enhanced auth
        // unless the user explicitly intends standard password auth.
        var omitConnectPassword = effectiveAuthMode is EnhancedAuthenticationMode.ScramSha256
            or EnhancedAuthenticationMode.ScramSha512
            or EnhancedAuthenticationMode.ScramSha1
            or EnhancedAuthenticationMode.KerberosGs2
            or EnhancedAuthenticationMode.KerberosGssapi
            or EnhancedAuthenticationMode.SaslPlain
            or EnhancedAuthenticationMode.SaslExternal
            or EnhancedAuthenticationMode.OAuthBearer
            or EnhancedAuthenticationMode.Jwt;

        if (!omitConnectPassword && (!string.IsNullOrEmpty(auth.UserName) || !string.IsNullOrEmpty(effectivePassword)))
        {
            builder.WithCredentials(auth.UserName, effectivePassword);
        }

        if (item.SessionOptions.SessionExpiryInterval > 0)
        {
            builder.WithSessionExpiryInterval((uint)item.SessionOptions.SessionExpiryInterval);
        }

        IEnhancedAuthSession? authSession = null;
        LoadedTlsCertificates? loadedCertificates = null;

        try
        {
            authSession = SetupEnhancedAuthentication(
                item,
                effectiveAuthMode,
                resolvedPassword,
                oauthToken,
                builder,
                kerberosContextFactory);

            if (server.SelectedTransport.Value == Transport.Tcp)
            {
                builder.WithTcpServer(server.Host, server.Port);
                builder.WithTcpServer(o => o.BufferSize = TcpBufferSize);
            }
            else
            {
                SetupWebSocket(server, oauthToken, auth.OAuth2, builder);
            }

            loadedCertificates = SetupTls(item, builder);
            SetupUserProperties(item, builder);

            return new MqttClientBuildContext
            {
                Options = builder.Build(),
                AuthSession = authSession,
                LoadedCertificates = loadedCertificates,
                AcquiredToken = oauthToken,
                EffectiveAuthMode = effectiveAuthMode
            };
        }
        catch
        {
            authSession?.Dispose();
            loadedCertificates?.Dispose();
            throw;
        }
    }

    internal static EnhancedAuthenticationMode DetermineEffectiveEnhancedAuthMode(
        AuthenticationOptionsViewModel auth,
        OAuth2TokenSnapshot? oauthToken)
    {
        if (oauthToken is not null && auth.OAuth2.IsEnabled)
        {
            if (auth.OAuth2.SelectedTokenTarget.Value == OAuth2TokenTarget.OAuthBearerEnhancedAuth)
            {
                return EnhancedAuthenticationMode.OAuthBearer;
            }

            if (auth.OAuth2.SelectedTokenTarget.Value == OAuth2TokenTarget.JwtEnhancedAuth)
            {
                return EnhancedAuthenticationMode.Jwt;
            }
        }

        var selected = auth.SelectedEnhancedAuthenticationMode.Value;
        if (selected == EnhancedAuthenticationMode.None && !string.IsNullOrWhiteSpace(auth.AuthenticationMethod))
        {
            return EnhancedAuthenticationMode.Custom;
        }

        return selected;
    }

    internal static byte[] BuildReAuthenticationData(
        ConnectionItemViewModel item,
        OAuth2TokenSnapshot freshToken)
    {
        var auth = item.AuthenticationOptions;
        var mode = DetermineEffectiveEnhancedAuthMode(auth, freshToken);
        return mode == EnhancedAuthenticationMode.OAuthBearer
            ? OAuthBearerAuthenticator.BuildClientInitialResponse(
                freshToken.AccessToken,
                auth.AuthorizationId,
                item.ServerOptions.Host,
                item.ServerOptions.SelectedTransport.Value == Transport.Tcp ? item.ServerOptions.Port : null)
            : Encoding.UTF8.GetBytes(freshToken.AccessToken);
    }

    static IEnhancedAuthSession? SetupEnhancedAuthentication(
        ConnectionItemViewModel item,
        EnhancedAuthenticationMode mode,
        string resolvedPassword,
        OAuth2TokenSnapshot? oauthToken,
        MqttClientOptionsBuilder builder,
        Func<KerberosAuthOptions, ProtectionLevel, INegotiateAuthContext>? kerberosContextFactory)
    {
        if (mode == EnhancedAuthenticationMode.None)
        {
            return null;
        }

        if (item.ServerOptions.SelectedProtocolVersion.Value != MqttProtocolVersion.V500)
        {
            throw new InvalidOperationException(
                $"Enhanced authentication ({EnhancedAuthenticationModeInfo.GetDisplayName(mode)}) requires MQTT protocol version 5.0.0.");
        }

        var auth = item.AuthenticationOptions;
        var methodOverride = string.IsNullOrWhiteSpace(auth.AuthenticationMethod) ? null : auth.AuthenticationMethod.Trim();

        if (mode == EnhancedAuthenticationMode.Custom)
        {
            if (string.IsNullOrWhiteSpace(auth.AuthenticationMethod))
            {
                throw new InvalidOperationException("Custom enhanced authentication requires an Authentication Method name.");
            }

            var resolvedData = EnvironmentVariableResolver.Resolve(auth.AuthenticationData);
            var bytes = string.IsNullOrWhiteSpace(resolvedData)
                ? []
                : Convert.FromBase64String(resolvedData.Trim());

            builder.WithEnhancedAuthentication(auth.AuthenticationMethod.Trim(), bytes);
            return null;
        }

        IEnhancedAuthSession session = mode switch
        {
            EnhancedAuthenticationMode.ScramSha256 => new ScramAuthenticator(
                HashAlgorithmName.SHA256,
                auth.UserName,
                resolvedPassword,
                auth.AuthorizationId,
                methodOverride),

            EnhancedAuthenticationMode.ScramSha512 => new ScramAuthenticator(
                HashAlgorithmName.SHA512,
                auth.UserName,
                resolvedPassword,
                auth.AuthorizationId,
                methodOverride),

            EnhancedAuthenticationMode.ScramSha1 => new ScramAuthenticator(
                HashAlgorithmName.SHA1,
                auth.UserName,
                resolvedPassword,
                auth.AuthorizationId,
                methodOverride),

            EnhancedAuthenticationMode.KerberosGs2 => new KerberosGs2Authenticator(
                BuildKerberosOptions(item, resolvedPassword, methodOverride),
                kerberosContextFactory),

            EnhancedAuthenticationMode.KerberosGssapi => new KerberosGssapiAuthenticator(
                BuildKerberosOptions(item, resolvedPassword, methodOverride),
                kerberosContextFactory),

            EnhancedAuthenticationMode.OAuthBearer => new OAuthBearerAuthenticator(
                ResolveBearerToken(auth, resolvedPassword, oauthToken),
                auth.AuthorizationId,
                item.ServerOptions.Host,
                item.ServerOptions.SelectedTransport.Value == Transport.Tcp ? item.ServerOptions.Port : null,
                methodOverride),

            EnhancedAuthenticationMode.Jwt => new JwtEnhancedAuthenticator(
                ResolveBearerToken(auth, resolvedPassword, oauthToken),
                methodOverride),

            EnhancedAuthenticationMode.SaslPlain => new SaslPlainAuthenticator(
                auth.UserName,
                resolvedPassword,
                auth.AuthorizationId,
                methodOverride),

            EnhancedAuthenticationMode.SaslExternal => new SaslExternalAuthenticator(
                auth.AuthorizationId,
                methodOverride),

            _ => throw new NotSupportedException($"Unsupported enhanced authentication mode '{mode}'.")
        };

        var initialData = session.SendInitialDataInConnect ? session.CreateInitialData() : null;
        builder.WithEnhancedAuthentication(session.MethodName, initialData ?? []);
        builder.WithEnhancedAuthenticationHandler(new MqttEnhancedAuthHandlerAdapter(session));

        return session;
    }

    static KerberosAuthOptions BuildKerberosOptions(
        ConnectionItemViewModel item,
        string resolvedPassword,
        string? methodOverride)
    {
        var auth = item.AuthenticationOptions;
        var (resolvedHost, _) = TlsBrokerInspectorService.ResolveHostAndPort(item.ServerOptions.Host, item.ServerOptions.Port);
        var spn = string.IsNullOrWhiteSpace(auth.KerberosServicePrincipalName)
            ? $"mqtt/{resolvedHost}"
            : auth.KerberosServicePrincipalName.Trim();

        return new KerberosAuthOptions(
            ServicePrincipalName: spn,
            AuthorizationId: auth.AuthorizationId,
            UserName: string.IsNullOrWhiteSpace(auth.UserName) ? null : auth.UserName.Trim(),
            Password: string.IsNullOrEmpty(resolvedPassword) ? null : resolvedPassword,
            Domain: string.IsNullOrWhiteSpace(auth.KerberosDomain) ? null : auth.KerberosDomain.Trim(),
            RequireMutualAuthentication: auth.KerberosRequireMutualAuthentication,
            SendInitialTokenInConnect: auth.KerberosSendInitialTokenInConnect,
            MethodNameOverride: methodOverride);
    }

    static string ResolveBearerToken(
        AuthenticationOptionsViewModel auth,
        string resolvedPassword,
        OAuth2TokenSnapshot? oauthToken)
    {
        if (oauthToken is not null && !string.IsNullOrWhiteSpace(oauthToken.AccessToken))
        {
            return oauthToken.AccessToken;
        }

        var staticToken = EnvironmentVariableResolver.Resolve(auth.OAuth2.StaticToken);
        if (!string.IsNullOrWhiteSpace(staticToken))
        {
            return staticToken.Trim();
        }

        if (!string.IsNullOrWhiteSpace(resolvedPassword))
        {
            return resolvedPassword.Trim();
        }

        throw new AuthenticationException(
            "No bearer/JWT token available. Configure the OAuth2/JWT token helper or provide a token in Password.");
    }

    static void SetupWebSocket(
        ServerOptionsViewModel server,
        OAuth2TokenSnapshot? oauthToken,
        OAuth2OptionsViewModel oauthOptions,
        MqttClientOptionsBuilder builder)
    {
        builder.WithWebSocketServer(o =>
        {
            o.WithUri(server.Host);

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in server.WebSocketHeaders)
            {
                if (string.IsNullOrWhiteSpace(header.Name))
                {
                    continue;
                }

                headers[header.Name.Trim()] = EnvironmentVariableResolver.Resolve(header.Value);
            }

            if (oauthToken is not null && oauthOptions.SelectedTokenTarget.Value == OAuth2TokenTarget.WebSocketAuthorizationHeader)
            {
                headers["Authorization"] = $"Bearer {oauthToken.AccessToken}";
            }

            if (headers.Count > 0)
            {
                o.WithRequestHeaders(headers);
            }

            var subProtocols = server.ParseWebSocketSubProtocols();
            if (subProtocols.Count > 0)
            {
                o.WithSubProtocols(subProtocols.ToList());
            }
        });
    }

    static LoadedTlsCertificates? SetupTls(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        if (source.ServerOptions.SelectedTlsVersion.Value == SslProtocols.None)
        {
            return null;
        }

        var server = source.ServerOptions;
        var clientConfigs = source.AuthenticationOptions.BuildClientCertificateConfigs(static v => EnvironmentVariableResolver.Resolve(v));
        var caConfigs = source.AuthenticationOptions.BuildCaCertificateConfigs();
        var loadedCertificates = CertificateBundleLoader.Load(clientConfigs, caConfigs);

        var (resolvedHost, _) = TlsBrokerInspectorService.ResolveHostAndPort(server.Host, server.Port);
        var effectiveTargetHost = string.IsNullOrWhiteSpace(server.SniTargetHost)
            ? resolvedHost
            : server.SniTargetHost.Trim();

        var alpnProtocols = server.ParseAlpnProtocols();

        target.WithTlsOptions(o =>
        {
            o.UseTls();
            o.WithSslProtocols(server.SelectedTlsVersion.Value);
            o.WithIgnoreCertificateChainErrors(server.IgnoreCertificateErrors);
            o.WithIgnoreCertificateRevocationErrors(server.IgnoreCertificateErrors);

            if (!string.IsNullOrWhiteSpace(server.SniTargetHost))
            {
                o.WithTargetHost(effectiveTargetHost);
            }

            if (alpnProtocols.Count > 0)
            {
                o.WithApplicationProtocols(alpnProtocols.Select(static p => new SslApplicationProtocol(p)).ToList());
            }

            if (loadedCertificates.TrustedCaCertificates.Count > 0)
            {
                o.WithTrustChain(loadedCertificates.TrustedCaCertificates);
            }

            if (server.IgnoreCertificateErrors)
            {
                o.WithAllowUntrustedCertificates();
                o.WithIgnoreCertificateChainErrors();
                o.WithIgnoreCertificateRevocationErrors();
            }

            var needsCustomValidation = server.IgnoreCertificateErrors ||
                                        loadedCertificates.TrustedCaCertificates.Count > 0 ||
                                        !string.IsNullOrWhiteSpace(server.PinnedCertificateSha256);

            if (needsCustomValidation)
            {
                o.WithCertificateValidationHandler(args =>
                {
                    var validation = TlsCertificateValidator.Validate(
                        args.Certificate,
                        args.Chain,
                        args.SslPolicyErrors,
                        effectiveTargetHost,
                        server.IgnoreCertificateErrors,
                        loadedCertificates.TrustedCaCertificates,
                        server.PinnedCertificateSha256);

                    return validation.IsValid;
                });
            }

            if (loadedCertificates.AllClientCertificates.Count > 0)
            {
                o.WithClientCertificates(loadedCertificates.AllClientCertificates);
                o.WithCertificateSelectionHandler(args =>
                    CertificateBundleLoader.SelectClientCertificate(
                        loadedCertificates,
                        args.AcceptableIssuers,
                        args.LocalCertificates)!);
            }
        });

        return loadedCertificates;
    }

    static void SetupUserProperties(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        foreach (var userProperty in source.SessionOptions.UserProperties.Items)
        {
            if (string.IsNullOrEmpty(userProperty.Name))
            {
                continue;
            }

            var resolvedValue = EnvironmentVariableResolver.Resolve(userProperty.Value);
            target.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(resolvedValue));
        }
    }
}
