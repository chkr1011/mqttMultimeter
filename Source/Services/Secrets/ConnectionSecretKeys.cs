namespace mqttMultimeter.Services.Secrets;

public static class ConnectionSecretKeys
{
    public static string Password(Guid connectionId) => $"connection:{connectionId:D}:password";

    public static string CertificatePassword(Guid connectionId) => $"connection:{connectionId:D}:certificate-password";

    public static string AuthenticationData(Guid connectionId) => $"connection:{connectionId:D}:auth-data";

    public static string OAuth2ClientSecret(Guid connectionId) => $"connection:{connectionId:D}:oauth2-client-secret";

    public static string OAuth2StaticToken(Guid connectionId) => $"connection:{connectionId:D}:oauth2-static-token";

    public static string ClientCertificatePassword(Guid connectionId, Guid certificateId) =>
        $"connection:{connectionId:D}:client-cert:{certificateId:D}:password";

    public static string ClientCertificatePrivateKeyPem(Guid connectionId, Guid certificateId) =>
        $"connection:{connectionId:D}:client-cert:{certificateId:D}:private-key-pem";

    public static string WebSocketHeaderValue(Guid connectionId, Guid headerId) =>
        $"connection:{connectionId:D}:ws-header:{headerId:D}:value";
}
