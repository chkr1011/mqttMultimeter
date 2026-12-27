using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using MQTTnet.Formatter;

namespace mqttMultimeter.Pages.Connection.State;

public sealed class ClientCertificateState
{
    public Guid Id { get; set; }

    public string? DisplayName { get; set; }

    public bool IsEnabled { get; set; } = true;

    public ClientCertificateSourceType SourceType { get; set; }

    public string? CertificatePath { get; set; }

    public string? PrivateKeyPath { get; set; }

    public string? ChainPath { get; set; }

    public string? CertificatePem { get; set; }

    public StoreLocation StoreLocation { get; set; }

    public string? StoreThumbprint { get; set; }

    public string? StoreSubject { get; set; }

    public bool SavePassword { get; set; }
}

public sealed class CaCertificateState
{
    public Guid Id { get; set; }

    public string? DisplayName { get; set; }

    public bool IsEnabled { get; set; } = true;

    public CaCertificateSourceType SourceType { get; set; }

    public string? FilePath { get; set; }

    public string? PemContent { get; set; }
}

public sealed class OAuth2State
{
    public OAuth2GrantType GrantType { get; set; }

    public OAuth2TokenTarget TokenTarget { get; set; }

    public OAuth2ClientAuthMethod ClientAuthMethod { get; set; }

    public string? TokenEndpoint { get; set; }

    public string? ClientId { get; set; }

    public string? Scope { get; set; }

    public string? Audience { get; set; }

    public bool SaveClientSecret { get; set; }

    public bool SaveStaticToken { get; set; }

    public bool ProactiveReAuthenticate { get; set; } = true;

    public int RefreshLeadSeconds { get; set; } = 60;
}

public sealed class WebSocketHeaderState
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; set; }

    public bool IsSecret { get; set; }

    public bool SaveSecretValue { get; set; }
}

public sealed class ConnectionState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EnhancedAuthenticationMode? EnhancedAuthenticationMode { get; set; }

    public string? AuthenticationMethod { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AuthorizationId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? KerberosServicePrincipalName { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? KerberosDomain { get; set; }

    public bool? KerberosRequireMutualAuthentication { get; set; }

    public bool? KerberosSendInitialTokenInConnect { get; set; }

    /// <summary>
    /// Legacy clear-text certificate password from older state files. Read for automatic migration to the OS secret store and never written back.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CertificatePassword { get; set; }

    public string? CertificatePath { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ClientCertificateState>? ClientCertificates { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CaCertificateState>? CaCertificates { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OAuth2State? OAuth2 { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SniTargetHost { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AlpnProtocols { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PinnedCertificateSha256 { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WebSocketSubProtocols { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<WebSocketHeaderState>? WebSocketHeaders { get; set; }

    public string? ClientId { get; set; }

    public bool? DropMessagesOnOverload { get; set; }

    public string? Host { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Id { get; set; }

    public bool IgnoreCertificateErrors { get; set; }

    public int KeepAliveInterval { get; set; }

    public int? MaxUiItems { get; set; }

    public string? Name { get; set; }

    public int Port { get; set; }

    public MqttProtocolVersion ProtocolVersion { get; set; }

    public bool SaveAuthenticationData { get; set; }

    public bool SaveCertificatePassword { get; set; }

    public bool SavePassword { get; set; }

    public SslProtocols TlsVersion { get; set; }

    public Transport Transport { get; set; }

    public string? UserName { get; set; }
}
