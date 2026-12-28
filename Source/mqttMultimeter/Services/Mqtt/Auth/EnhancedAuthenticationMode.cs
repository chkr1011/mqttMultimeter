namespace mqttMultimeter.Services.Mqtt.Auth;

public enum EnhancedAuthenticationMode
{
    None = 0,
    Custom = 1,
    ScramSha256 = 2,
    ScramSha512 = 3,
    ScramSha1 = 4,
    KerberosGs2 = 5,
    KerberosGssapi = 6,
    OAuthBearer = 7,
    Jwt = 8,
    SaslPlain = 9,
    SaslExternal = 10
}

public static class EnhancedAuthenticationModeInfo
{
    public static string GetDisplayName(EnhancedAuthenticationMode mode) => mode switch
    {
        EnhancedAuthenticationMode.None => "None (Standard)",
        EnhancedAuthenticationMode.Custom => "Custom (Static Method & Base64 Data)",
        EnhancedAuthenticationMode.ScramSha256 => "SCRAM-SHA-256 (RFC 7677)",
        EnhancedAuthenticationMode.ScramSha512 => "SCRAM-SHA-512 (RFC 5802)",
        EnhancedAuthenticationMode.ScramSha1 => "SCRAM-SHA-1 (RFC 5802)",
        EnhancedAuthenticationMode.KerberosGs2 => "Kerberos GS2-KRB5 (MQTT 5.0 / RFC 5801)",
        EnhancedAuthenticationMode.KerberosGssapi => "Kerberos GSSAPI (RFC 4752)",
        EnhancedAuthenticationMode.OAuthBearer => "OAUTHBEARER (RFC 7628)",
        EnhancedAuthenticationMode.Jwt => "JWT (Enhanced Auth)",
        EnhancedAuthenticationMode.SaslPlain => "SASL PLAIN (RFC 4616)",
        EnhancedAuthenticationMode.SaslExternal => "SASL EXTERNAL (mTLS / RFC 4422)",
        _ => mode.ToString()
    };

    public static string GetDefaultMethodName(EnhancedAuthenticationMode mode) => mode switch
    {
        EnhancedAuthenticationMode.ScramSha256 => "SCRAM-SHA-256",
        EnhancedAuthenticationMode.ScramSha512 => "SCRAM-SHA-512",
        EnhancedAuthenticationMode.ScramSha1 => "SCRAM-SHA-1",
        EnhancedAuthenticationMode.KerberosGs2 => "GS2-KRB5",
        EnhancedAuthenticationMode.KerberosGssapi => "GSSAPI",
        EnhancedAuthenticationMode.OAuthBearer => "OAUTHBEARER",
        EnhancedAuthenticationMode.Jwt => "JWT",
        EnhancedAuthenticationMode.SaslPlain => "PLAIN",
        EnhancedAuthenticationMode.SaslExternal => "EXTERNAL",
        _ => string.Empty
    };

    public static bool RequiresMqtt5(EnhancedAuthenticationMode mode) =>
        mode != EnhancedAuthenticationMode.None;

    public static bool SupportsProactiveReAuthentication(EnhancedAuthenticationMode mode) =>
        mode is EnhancedAuthenticationMode.OAuthBearer
            or EnhancedAuthenticationMode.Jwt
            or EnhancedAuthenticationMode.Custom;
}
