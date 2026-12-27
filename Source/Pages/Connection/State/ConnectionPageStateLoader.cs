using mqttMultimeter.Services.Secrets;

namespace mqttMultimeter.Pages.Connection.State;

public static class ConnectionPageStateLoader
{
    public static void Apply(ConnectionPageViewModel target, ConnectionPageState? state, ISecretStore? secretStore = null)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (state == null)
        {
            AddDemoEntries(target);
            return;
        }

        Append(target, state, secretStore, generateNewIds: false);
    }

    public static IReadOnlyList<ConnectionItemViewModel> Append(
        ConnectionPageViewModel target,
        ConnectionPageState state,
        ISecretStore? secretStore = null,
        bool generateNewIds = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(state);

        var addedItems = new List<ConnectionItemViewModel>(state.Connections.Count);

        foreach (var connectionState in state.Connections)
        {
            if (connectionState == null)
            {
                continue;
            }

            var item = CreateItem(target, connectionState, secretStore, generateNewIds);
            target.Items.Collection.Add(item);
            addedItems.Add(item);
        }

        return addedItems;
    }

    static void AddDemoEntries(ConnectionPageViewModel target)
    {
        target.Items.Collection.Add(new ConnectionItemViewModel(target)
        {
            Name = "localhost",
            ServerOptions =
            {
                Host = "localhost"
            }
        });

        target.Items.Collection.Add(new ConnectionItemViewModel(target)
        {
            Name = "Hive MQ",
            ServerOptions =
            {
                Host = "broker.hivemq.com"
            }
        });

        target.Items.Collection.Add(new ConnectionItemViewModel(target)
        {
            Name = "Mosquitto Test",
            ServerOptions =
            {
                Host = "test.mosquitto.org"
            }
        });
    }

    static ConnectionItemViewModel CreateItem(
        ConnectionPageViewModel ownerPage,
        ConnectionState state,
        ISecretStore? secretStore,
        bool generateNewIds)
    {
        var id = !generateNewIds && state.Id is { } existingId && existingId != Guid.Empty
            ? existingId
            : Guid.NewGuid();

        var hasLegacyCertificatePassword = !string.IsNullOrEmpty(state.CertificatePassword);
        var savePassword = !generateNewIds && state.SavePassword;
        var saveAuthenticationData = !generateNewIds && state.SaveAuthenticationData;
        var saveCertificatePassword = !generateNewIds && (state.SaveCertificatePassword || hasLegacyCertificatePassword);

        var password = string.Empty;
        var authenticationData = string.Empty;
        var certificatePassword = string.Empty;

        if (!generateNewIds)
        {
            if (savePassword && secretStore is { IsAvailable: true })
            {
                password = secretStore.GetSecret(ConnectionSecretKeys.Password(id)) ?? string.Empty;
            }

            if (saveAuthenticationData && secretStore is { IsAvailable: true })
            {
                authenticationData = secretStore.GetSecret(ConnectionSecretKeys.AuthenticationData(id)) ?? string.Empty;
            }

            if (hasLegacyCertificatePassword)
            {
                certificatePassword = state.CertificatePassword!;
                if (secretStore is { IsAvailable: true })
                {
                    secretStore.SetSecret(ConnectionSecretKeys.CertificatePassword(id), certificatePassword);
                }
            }
            else if (saveCertificatePassword && secretStore is { IsAvailable: true })
            {
                certificatePassword = secretStore.GetSecret(ConnectionSecretKeys.CertificatePassword(id)) ?? string.Empty;
            }
        }

        var item = new ConnectionItemViewModel(ownerPage)
        {
            Id = id,
            Name = state.Name ?? string.Empty,
            ServerOptions =
            {
                Host = state.Host ?? string.Empty,
                Port = state.Port,
                IgnoreCertificateErrors = state.IgnoreCertificateErrors
            },
            SessionOptions =
            {
                KeepAliveInterval = state.KeepAliveInterval
            },
            AuthenticationOptions =
            {
                UserName = state.UserName ?? string.Empty,
                Password = password,
                SavePassword = savePassword,
                AuthenticationMethod = state.AuthenticationMethod ?? string.Empty,
                AuthenticationData = authenticationData,
                SaveAuthenticationData = saveAuthenticationData,
                CertificatePath = state.CertificatePath ?? string.Empty,
                CertificatePassword = certificatePassword,
                SaveCertificatePassword = saveCertificatePassword
            },
            MessageProcessingOptions =
            {
                MaxUiItems = state.MaxUiItems is > 0
                    ? Math.Clamp(state.MaxUiItems.Value, MessageProcessingOptionsViewModel.MinMaxUiItems, MessageProcessingOptionsViewModel.MaxMaxUiItems)
                    : MessageProcessingOptionsViewModel.DefaultMaxUiItems,
                DropMessagesOnOverload = state.DropMessagesOnOverload ?? MessageProcessingOptionsViewModel.DefaultDropMessagesOnOverload
            }
        };

        // A generated ID stays new at each start. Otherwise a second instance of the app would use
        // the same ID and the broker would disconnect the first one.
        if (state.ClientId != null && !SessionOptionsViewModel.IsGeneratedClientId(state.ClientId))
        {
            item.SessionOptions.ClientId = state.ClientId;
        }

        item.ServerOptions.SelectedTransport = item.ServerOptions.Transports.FirstOrDefault(t => t.Value.Equals(state.Transport)) ?? item.ServerOptions.Transports.First();

        item.ServerOptions.SelectedTlsVersion = item.ServerOptions.TlsVersions.FirstOrDefault(t => t.Value.Equals(state.TlsVersion)) ?? item.ServerOptions.TlsVersions.First();

        item.ServerOptions.SelectedProtocolVersion = item.ServerOptions.ProtocolVersions.FirstOrDefault(p => p.Value.Equals(state.ProtocolVersion)) ??
                                                     item.ServerOptions.ProtocolVersions.First();

        return item;
    }
}