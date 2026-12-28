namespace mqttMultimeter.Services.Secrets;

public sealed class NullSecretStore(string? unavailableReason = null) : ISecretStore
{
    public static NullSecretStore Instance { get; } = new("No supported OS credential store is available on this platform.");

    public bool IsAvailable => false;

    public string? UnavailableReason { get; } = unavailableReason;

    public string? GetSecret(string key) => null;

    public void SetSecret(string key, string value)
    {
    }

    public void DeleteSecret(string key)
    {
    }
}
