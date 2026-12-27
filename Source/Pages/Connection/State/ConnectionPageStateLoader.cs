using mqttMultimeter.Services.Mqtt.Auth;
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
                IgnoreCertificateErrors = state.IgnoreCertificateErrors,
                SniTargetHost = state.SniTargetHost ?? string.Empty,
                AlpnProtocols = state.AlpnProtocols ?? string.Empty,
                PinnedCertificateSha256 = state.PinnedCertificateSha256 ?? string.Empty,
                WebSocketSubProtocols = state.WebSocketSubProtocols ?? string.Empty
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
                AuthorizationId = state.AuthorizationId ?? string.Empty,
                KerberosServicePrincipalName = state.KerberosServicePrincipalName ?? string.Empty,
                KerberosDomain = state.KerberosDomain ?? string.Empty,
                KerberosRequireMutualAuthentication = state.KerberosRequireMutualAuthentication ?? true,
                KerberosSendInitialTokenInConnect = state.KerberosSendInitialTokenInConnect ?? false,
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

        var effectiveEnhancedMode = ResolveEnhancedAuthMode(state);
        item.AuthenticationOptions.SelectEnhancedAuthenticationMode(effectiveEnhancedMode);

        LoadClientCertificates(item, state, secretStore, generateNewIds);
        LoadCaCertificates(item, state);
        LoadOAuth2(item, state, secretStore, generateNewIds);
        LoadWebSocketHeaders(item, state, secretStore, generateNewIds);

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

    static EnhancedAuthenticationMode ResolveEnhancedAuthMode(ConnectionState state)
    {
        if (state.EnhancedAuthenticationMode.HasValue)
        {
            return state.EnhancedAuthenticationMode.Value;
        }

        // Legacy state files only stored AuthenticationMethod + Base64 AuthenticationData -> map to Custom.
        return !string.IsNullOrWhiteSpace(state.AuthenticationMethod)
            ? EnhancedAuthenticationMode.Custom
            : EnhancedAuthenticationMode.None;
    }

    static void LoadClientCertificates(
        ConnectionItemViewModel item,
        ConnectionState state,
        ISecretStore? secretStore,
        bool generateNewIds)
    {
        if (state.ClientCertificates is not { Count: > 0 })
        {
            return;
        }

        foreach (var certState in state.ClientCertificates)
        {
            var certId = !generateNewIds && certState.Id != Guid.Empty ? certState.Id : Guid.NewGuid();
            var saveCertPassword = !generateNewIds && certState.SavePassword;
            var certPassword = string.Empty;
            var privateKeyPem = string.Empty;

            if (!generateNewIds && saveCertPassword && secretStore is { IsAvailable: true })
            {
                certPassword = secretStore.GetSecret(ConnectionSecretKeys.ClientCertificatePassword(item.Id, certId)) ?? string.Empty;
                privateKeyPem = secretStore.GetSecret(ConnectionSecretKeys.ClientCertificatePrivateKeyPem(item.Id, certId)) ?? string.Empty;
            }

            var vm = new ClientCertificateItemViewModel
            {
                Id = certId,
                DisplayName = certState.DisplayName ?? "Client Certificate",
                IsEnabled = certState.IsEnabled,
                CertificatePath = certState.CertificatePath ?? string.Empty,
                PrivateKeyPath = certState.PrivateKeyPath ?? string.Empty,
                ChainPath = certState.ChainPath ?? string.Empty,
                CertificatePem = certState.CertificatePem ?? string.Empty,
                PrivateKeyPem = privateKeyPem,
                Password = certPassword,
                SavePassword = saveCertPassword,
                StoreThumbprint = certState.StoreThumbprint ?? string.Empty,
                StoreSubject = certState.StoreSubject ?? string.Empty
            };

            vm.SelectedSourceType = vm.SourceTypes.FirstOrDefault(s => s.Value == certState.SourceType) ?? vm.SourceTypes[0];
            vm.SelectedStoreLocation = vm.StoreLocations.FirstOrDefault(l => l.Value == certState.StoreLocation) ?? vm.StoreLocations[0];
            item.AuthenticationOptions.ClientCertificates.Add(vm);
        }
    }

    static void LoadCaCertificates(ConnectionItemViewModel item, ConnectionState state)
    {
        if (state.CaCertificates is not { Count: > 0 })
        {
            return;
        }

        foreach (var caState in state.CaCertificates)
        {
            var vm = new CaCertificateItemViewModel
            {
                Id = caState.Id != Guid.Empty ? caState.Id : Guid.NewGuid(),
                DisplayName = caState.DisplayName ?? "Custom CA Chain",
                IsEnabled = caState.IsEnabled,
                FilePath = caState.FilePath ?? string.Empty,
                PemContent = caState.PemContent ?? string.Empty
            };

            vm.SelectedSourceType = vm.SourceTypes.FirstOrDefault(s => s.Value == caState.SourceType) ?? vm.SourceTypes[0];
            item.AuthenticationOptions.CaCertificates.Add(vm);
        }
    }

    static void LoadOAuth2(
        ConnectionItemViewModel item,
        ConnectionState state,
        ISecretStore? secretStore,
        bool generateNewIds)
    {
        if (state.OAuth2 is null)
        {
            return;
        }

        var oauth = item.AuthenticationOptions.OAuth2;
        oauth.SelectedGrantType = oauth.GrantTypes.FirstOrDefault(g => g.Value == state.OAuth2.GrantType) ?? oauth.GrantTypes[0];
        oauth.SelectedTokenTarget = oauth.TokenTargets.FirstOrDefault(t => t.Value == state.OAuth2.TokenTarget) ?? oauth.TokenTargets[0];
        oauth.SelectedClientAuthMethod = oauth.ClientAuthMethods.FirstOrDefault(m => m.Value == state.OAuth2.ClientAuthMethod) ?? oauth.ClientAuthMethods[0];
        oauth.TokenEndpoint = state.OAuth2.TokenEndpoint ?? string.Empty;
        oauth.ClientId = state.OAuth2.ClientId ?? string.Empty;
        oauth.Scope = state.OAuth2.Scope ?? string.Empty;
        oauth.Audience = state.OAuth2.Audience ?? string.Empty;
        oauth.ProactiveReAuthenticate = state.OAuth2.ProactiveReAuthenticate;
        oauth.RefreshLeadSeconds = state.OAuth2.RefreshLeadSeconds > 0 ? state.OAuth2.RefreshLeadSeconds : 60;

        oauth.SaveClientSecret = !generateNewIds && state.OAuth2.SaveClientSecret;
        oauth.SaveStaticToken = !generateNewIds && state.OAuth2.SaveStaticToken;

        if (!generateNewIds && secretStore is { IsAvailable: true })
        {
            if (oauth.SaveClientSecret)
            {
                oauth.ClientSecret = secretStore.GetSecret(ConnectionSecretKeys.OAuth2ClientSecret(item.Id)) ?? string.Empty;
            }

            if (oauth.SaveStaticToken)
            {
                oauth.StaticToken = secretStore.GetSecret(ConnectionSecretKeys.OAuth2StaticToken(item.Id)) ?? string.Empty;
            }
        }
    }

    static void LoadWebSocketHeaders(
        ConnectionItemViewModel item,
        ConnectionState state,
        ISecretStore? secretStore,
        bool generateNewIds)
    {
        if (state.WebSocketHeaders is not { Count: > 0 })
        {
            return;
        }

        foreach (var headerState in state.WebSocketHeaders)
        {
            var headerId = !generateNewIds && headerState.Id != Guid.Empty ? headerState.Id : Guid.NewGuid();
            var saveSecret = !generateNewIds && headerState.IsSecret && headerState.SaveSecretValue;
            var value = headerState.Value ?? string.Empty;

            if (headerState.IsSecret && saveSecret && secretStore is { IsAvailable: true })
            {
                value = secretStore.GetSecret(ConnectionSecretKeys.WebSocketHeaderValue(item.Id, headerId)) ?? string.Empty;
            }

            item.ServerOptions.WebSocketHeaders.Add(new WebSocketHeaderItemViewModel
            {
                Id = headerId,
                Name = headerState.Name ?? string.Empty,
                Value = value,
                IsSecret = headerState.IsSecret,
                SaveSecretValue = saveSecret
            });
        }
    }
}
