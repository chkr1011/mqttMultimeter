using mqttMultimeter.Services.Secrets;

namespace mqttMultimeter.Pages.Connection;

internal sealed class ConnectionSecretPersistence(ISecretStore secretStore)
{
    readonly ISecretStore _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
    readonly Dictionary<Guid, TrackedConnectionSecrets> _trackedConnections = [];

    public ISecretStore SecretStore => _secretStore;

    public bool IsAvailable => _secretStore.IsAvailable;

    public string? UnavailableReason => _secretStore.UnavailableReason;

    public void TrackConnections(IEnumerable<ConnectionItemViewModel> items)
    {
        _trackedConnections.Clear();
        foreach (var item in items)
        {
            _trackedConnections[item.Id] = CaptureTrackedSecrets(item);
        }
    }

    public void Persist(IEnumerable<ConnectionItemViewModel> items)
    {
        if (!_secretStore.IsAvailable)
        {
            return;
        }

        var currentMap = new Dictionary<Guid, TrackedConnectionSecrets>();

        foreach (var item in items)
        {
            var tracked = CaptureTrackedSecrets(item);
            currentMap[item.Id] = tracked;

            var auth = item.AuthenticationOptions;
            var oauth = auth.OAuth2;

            PersistSecret(ConnectionSecretKeys.Password(item.Id), auth.SavePassword, auth.Password);
            PersistSecret(ConnectionSecretKeys.AuthenticationData(item.Id), auth.SaveAuthenticationData, auth.AuthenticationData);
            PersistSecret(ConnectionSecretKeys.CertificatePassword(item.Id), auth.SaveCertificatePassword, auth.CertificatePassword);
            PersistSecret(ConnectionSecretKeys.OAuth2ClientSecret(item.Id), oauth.SaveClientSecret, oauth.ClientSecret);
            PersistSecret(ConnectionSecretKeys.OAuth2StaticToken(item.Id), oauth.SaveStaticToken, oauth.StaticToken);

            foreach (var cert in auth.ClientCertificates)
            {
                PersistSecret(ConnectionSecretKeys.ClientCertificatePassword(item.Id, cert.Id), cert.SavePassword, cert.Password);
                PersistSecret(ConnectionSecretKeys.ClientCertificatePrivateKeyPem(item.Id, cert.Id), cert.SavePassword, cert.PrivateKeyPem);
            }

            foreach (var header in item.ServerOptions.WebSocketHeaders)
            {
                PersistSecret(
                    ConnectionSecretKeys.WebSocketHeaderValue(item.Id, header.Id),
                    header.IsSecret && header.SaveSecretValue,
                    header.Value);
            }

            // Delete secrets belonging to removed client certs or headers on this connection.
            if (_trackedConnections.TryGetValue(item.Id, out var previous))
            {
                foreach (var removedCertId in previous.ClientCertificateIds.Except(tracked.ClientCertificateIds))
                {
                    _secretStore.DeleteSecret(ConnectionSecretKeys.ClientCertificatePassword(item.Id, removedCertId));
                    _secretStore.DeleteSecret(ConnectionSecretKeys.ClientCertificatePrivateKeyPem(item.Id, removedCertId));
                }

                foreach (var removedHeaderId in previous.WebSocketHeaderIds.Except(tracked.WebSocketHeaderIds))
                {
                    _secretStore.DeleteSecret(ConnectionSecretKeys.WebSocketHeaderValue(item.Id, removedHeaderId));
                }
            }
        }

        foreach (var (removedId, previous) in _trackedConnections)
        {
            if (currentMap.ContainsKey(removedId))
            {
                continue;
            }

            _secretStore.DeleteSecret(ConnectionSecretKeys.Password(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.AuthenticationData(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.CertificatePassword(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.OAuth2ClientSecret(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.OAuth2StaticToken(removedId));

            foreach (var certId in previous.ClientCertificateIds)
            {
                _secretStore.DeleteSecret(ConnectionSecretKeys.ClientCertificatePassword(removedId, certId));
                _secretStore.DeleteSecret(ConnectionSecretKeys.ClientCertificatePrivateKeyPem(removedId, certId));
            }

            foreach (var headerId in previous.WebSocketHeaderIds)
            {
                _secretStore.DeleteSecret(ConnectionSecretKeys.WebSocketHeaderValue(removedId, headerId));
            }
        }

        _trackedConnections.Clear();
        foreach (var kvp in currentMap)
        {
            _trackedConnections[kvp.Key] = kvp.Value;
        }
    }

    static TrackedConnectionSecrets CaptureTrackedSecrets(ConnectionItemViewModel item) => new(
        item.AuthenticationOptions.ClientCertificates.Select(static c => c.Id).ToHashSet(),
        item.ServerOptions.WebSocketHeaders.Select(static h => h.Id).ToHashSet());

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

    sealed record TrackedConnectionSecrets(
        HashSet<Guid> ClientCertificateIds,
        HashSet<Guid> WebSocketHeaderIds);
}
