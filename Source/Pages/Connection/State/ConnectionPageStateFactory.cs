using mqttMultimeter.Services.Mqtt.Auth;

namespace mqttMultimeter.Pages.Connection.State;

public static class ConnectionPageStateFactory
{
    public static ConnectionPageState Create(ConnectionPageViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        return Create(viewModel.Items.Collection, includeSecrets: true);
    }

    public static ConnectionPageState Create(IEnumerable<ConnectionItemViewModel> items, bool includeSecrets = true)
    {
        ArgumentNullException.ThrowIfNull(items);

        var state = new ConnectionPageState();

        foreach (var item in items)
        {
            state.Connections.Add(Create(item, includeSecrets));
        }

        return state;
    }

    public static ConnectionState Create(ConnectionItemViewModel item, bool includeSecrets = true)
    {
        ArgumentNullException.ThrowIfNull(item);

        var auth = item.AuthenticationOptions;
        var server = item.ServerOptions;

        var itemState = new ConnectionState
        {
            Name = item.Name,
            Host = server.Host,
            Port = server.Port,
            ClientId = item.SessionOptions.ClientId,
            UserName = auth.UserName,
            EnhancedAuthenticationMode = auth.SelectedEnhancedAuthenticationMode.Value,
            AuthenticationMethod = auth.AuthenticationMethod,
            AuthorizationId = string.IsNullOrEmpty(auth.AuthorizationId) ? null : auth.AuthorizationId,
            KerberosServicePrincipalName = string.IsNullOrEmpty(auth.KerberosServicePrincipalName) ? null : auth.KerberosServicePrincipalName,
            KerberosDomain = string.IsNullOrEmpty(auth.KerberosDomain) ? null : auth.KerberosDomain,
            KerberosRequireMutualAuthentication = auth.IsKerberosAuth ? auth.KerberosRequireMutualAuthentication : null,
            KerberosSendInitialTokenInConnect = auth.IsKerberosAuth ? auth.KerberosSendInitialTokenInConnect : null,
            ProtocolVersion = server.SelectedProtocolVersion.Value,
            KeepAliveInterval = item.SessionOptions.KeepAliveInterval,
            Transport = server.SelectedTransport.Value,
            TlsVersion = server.SelectedTlsVersion.Value,
            IgnoreCertificateErrors = server.IgnoreCertificateErrors,
            SniTargetHost = string.IsNullOrWhiteSpace(server.SniTargetHost) ? null : server.SniTargetHost,
            AlpnProtocols = string.IsNullOrWhiteSpace(server.AlpnProtocols) ? null : server.AlpnProtocols,
            PinnedCertificateSha256 = string.IsNullOrWhiteSpace(server.PinnedCertificateSha256) ? null : server.PinnedCertificateSha256,
            WebSocketSubProtocols = string.IsNullOrWhiteSpace(server.WebSocketSubProtocols) ? null : server.WebSocketSubProtocols,
            CertificatePath = auth.CertificatePath,
            MaxUiItems = item.MessageProcessingOptions.MaxUiItems,
            DropMessagesOnOverload = item.MessageProcessingOptions.DropMessagesOnOverload
        };

        if (auth.ClientCertificates.Count > 0)
        {
            itemState.ClientCertificates = auth.ClientCertificates.Select(c => new ClientCertificateState
            {
                Id = c.Id,
                DisplayName = c.DisplayName,
                IsEnabled = c.IsEnabled,
                SourceType = c.SelectedSourceType.Value,
                CertificatePath = c.CertificatePath,
                PrivateKeyPath = c.PrivateKeyPath,
                ChainPath = c.ChainPath,
                CertificatePem = c.CertificatePem,
                StoreLocation = c.SelectedStoreLocation.Value,
                StoreThumbprint = c.StoreThumbprint,
                StoreSubject = c.StoreSubject,
                SavePassword = includeSecrets && c.SavePassword
            }).ToList();
        }

        if (auth.CaCertificates.Count > 0)
        {
            itemState.CaCertificates = auth.CaCertificates.Select(c => new CaCertificateState
            {
                Id = c.Id,
                DisplayName = c.DisplayName,
                IsEnabled = c.IsEnabled,
                SourceType = c.SelectedSourceType.Value,
                FilePath = c.FilePath,
                PemContent = c.PemContent
            }).ToList();
        }

        if (auth.OAuth2.SelectedGrantType.Value != OAuth2GrantType.None)
        {
            itemState.OAuth2 = new OAuth2State
            {
                GrantType = auth.OAuth2.SelectedGrantType.Value,
                TokenTarget = auth.OAuth2.SelectedTokenTarget.Value,
                ClientAuthMethod = auth.OAuth2.SelectedClientAuthMethod.Value,
                TokenEndpoint = auth.OAuth2.TokenEndpoint,
                ClientId = auth.OAuth2.ClientId,
                Scope = auth.OAuth2.Scope,
                Audience = auth.OAuth2.Audience,
                SaveClientSecret = includeSecrets && auth.OAuth2.SaveClientSecret,
                SaveStaticToken = includeSecrets && auth.OAuth2.SaveStaticToken,
                ProactiveReAuthenticate = auth.OAuth2.ProactiveReAuthenticate,
                RefreshLeadSeconds = auth.OAuth2.RefreshLeadSeconds
            };
        }

        if (server.WebSocketHeaders.Count > 0)
        {
            itemState.WebSocketHeaders = server.WebSocketHeaders.Select(h => new WebSocketHeaderState
            {
                Id = h.Id,
                Name = h.Name,
                // Never write secret WebSocket header values to JSON (saved in OS secret store when opted in).
                Value = h.IsSecret ? null : h.Value,
                IsSecret = h.IsSecret,
                SaveSecretValue = includeSecrets && h.IsSecret && h.SaveSecretValue
            }).ToList();
        }

        if (includeSecrets)
        {
            itemState.Id = item.Id;
            itemState.SavePassword = auth.SavePassword;
            itemState.SaveAuthenticationData = auth.SaveAuthenticationData;
            itemState.SaveCertificatePassword = auth.SaveCertificatePassword;
        }

        return itemState;
    }
}
