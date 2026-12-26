namespace mqttMultimeter.Services.Secrets;

public static class ConnectionSecretKeys
{
    public static string Password(Guid connectionId) => $"connection:{connectionId:D}:password";

    public static string CertificatePassword(Guid connectionId) => $"connection:{connectionId:D}:certificate-password";

    public static string AuthenticationData(Guid connectionId) => $"connection:{connectionId:D}:auth-data";
}
