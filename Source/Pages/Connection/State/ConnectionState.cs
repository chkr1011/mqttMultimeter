using System.Security.Authentication;
using System.Text.Json.Serialization;
using MQTTnet.Formatter;

namespace mqttMultimeter.Pages.Connection.State;

public sealed class ConnectionState
{
    public string? AuthenticationMethod { get; set; }

    /// <summary>
    /// Legacy clear-text certificate password from older state files. Read for automatic migration to the OS secret store and never written back.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CertificatePassword { get; set; }

    public string? CertificatePath { get; set; }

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