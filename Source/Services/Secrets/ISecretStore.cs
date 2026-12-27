namespace mqttMultimeter.Services.Secrets;

public interface ISecretStore
{
    bool IsAvailable { get; }

    string? UnavailableReason { get; }

    string? GetSecret(string key);

    void SetSecret(string key, string value);

    void DeleteSecret(string key);
}
