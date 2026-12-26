using mqttMultimeter.Services.Secrets;

namespace mqttMultimeter.Pages.Connection;

internal sealed class ConnectionSecretPersistence(ISecretStore secretStore)
{
    readonly ISecretStore _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
    readonly HashSet<Guid> _trackedConnectionIds = [];

    public ISecretStore SecretStore => _secretStore;

    public bool IsAvailable => _secretStore.IsAvailable;

    public string? UnavailableReason => _secretStore.UnavailableReason;

    public void TrackConnections(IEnumerable<ConnectionItemViewModel> items)
    {
        _trackedConnectionIds.Clear();
        foreach (var item in items)
        {
            _trackedConnectionIds.Add(item.Id);
        }
    }

    public void Persist(IEnumerable<ConnectionItemViewModel> items)
    {
        if (!_secretStore.IsAvailable)
        {
            return;
        }

        var currentIds = new HashSet<Guid>();

        foreach (var item in items)
        {
            currentIds.Add(item.Id);
            var auth = item.AuthenticationOptions;

            PersistSecret(ConnectionSecretKeys.Password(item.Id), auth.SavePassword, auth.Password);
            PersistSecret(ConnectionSecretKeys.AuthenticationData(item.Id), auth.SaveAuthenticationData, auth.AuthenticationData);
            PersistSecret(ConnectionSecretKeys.CertificatePassword(item.Id), auth.SaveCertificatePassword, auth.CertificatePassword);
        }

        foreach (var removedId in _trackedConnectionIds)
        {
            if (currentIds.Contains(removedId))
            {
                continue;
            }

            _secretStore.DeleteSecret(ConnectionSecretKeys.Password(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.AuthenticationData(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.CertificatePassword(removedId));
        }

        _trackedConnectionIds.Clear();
        foreach (var id in currentIds)
        {
            _trackedConnectionIds.Add(id);
        }
    }

    void PersistSecret(string key, bool shouldSave, string value)
    {
        if (shouldSave && !string.IsNullOrEmpty(value))
        {
            _secretStore.SetSecret(key, value);
        }
        else
        {
            _secretStore.DeleteSecret(key);
        }
    }
}
