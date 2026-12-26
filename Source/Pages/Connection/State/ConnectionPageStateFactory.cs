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

        var itemState = new ConnectionState
        {
            Name = item.Name,
            Host = item.ServerOptions.Host,
            Port = item.ServerOptions.Port,
            ClientId = item.SessionOptions.ClientId,
            UserName = item.AuthenticationOptions.UserName,
            AuthenticationMethod = item.AuthenticationOptions.AuthenticationMethod,
            ProtocolVersion = item.ServerOptions.SelectedProtocolVersion.Value,
            KeepAliveInterval = item.SessionOptions.KeepAliveInterval,
            Transport = item.ServerOptions.SelectedTransport.Value,
            TlsVersion = item.ServerOptions.SelectedTlsVersion.Value,
            IgnoreCertificateErrors = item.ServerOptions.IgnoreCertificateErrors,
            CertificatePath = item.AuthenticationOptions.CertificatePath,
            MaxUiItems = item.MessageProcessingOptions.MaxUiItems,
            DropMessagesOnOverload = item.MessageProcessingOptions.DropMessagesOnOverload
        };

        if (includeSecrets)
        {
            itemState.Id = item.Id;
            itemState.SavePassword = item.AuthenticationOptions.SavePassword;
            itemState.SaveAuthenticationData = item.AuthenticationOptions.SaveAuthenticationData;
            itemState.SaveCertificatePassword = item.AuthenticationOptions.SaveCertificatePassword;
        }

        return itemState;
    }
}