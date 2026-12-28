using System.Collections.Generic;
using mqttMultimeter.Services.Secrets;

namespace mqttMultimeter.Tests.TestInfrastructure;

public sealed class InMemorySecretStore(bool isAvailable = true, string? unavailableReason = null) : ISecretStore
{
    readonly Dictionary<string, string> _secrets = [];

    public bool IsAvailable { get; } = isAvailable;

    public string? UnavailableReason { get; } = isAvailable ? null : unavailableReason ?? "Secret store unavailable in test.";

    public IReadOnlyDictionary<string, string> Secrets => _secrets;

    public string? GetSecret(string key)
    {
        return IsAvailable && _secrets.TryGetValue(key, out var value) ? value : null;
    }

    public void SetSecret(string key, string value)
    {
        if (!IsAvailable)
        {
            return;
        }

        _secrets[key] = value;
    }

    public void DeleteSecret(string key)
    {
        if (!IsAvailable)
        {
            return;
        }

        _secrets.Remove(key);
    }
}
