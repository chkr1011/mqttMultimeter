using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Tls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ConnectionItemViewModel : BaseViewModel
{
    public ConnectionItemViewModel(ConnectionPageViewModel ownerPage)
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));

        SessionOptions.UserProperties.AddEmptyItem();

        Name = string.Empty;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ConnectionPageViewModel OwnerPage { get; }

    public ConnectResponseViewModel Response { get; } = new();

    public TlsInspectionViewModel TlsInspection { get; } = new();

    public AuthenticationOptionsViewModel AuthenticationOptions { get; } = new();

    public MessageProcessingOptionsViewModel MessageProcessingOptions { get; } = new();

    public ServerOptionsViewModel ServerOptions { get; } = new();

    public SessionOptionsViewModel SessionOptions { get; } = new();

    public Task Connect()
    {
        return OwnerPage.Connect(this);
    }

    public Task Disconnect()
    {
        return OwnerPage.Disconnect(this);
    }

    public Task ReAuthenticate()
    {
        return OwnerPage.ReAuthenticate(this);
    }

    public Task InspectTls()
    {
        return OwnerPage.InspectTls(this);
    }

    public Task AcquireOAuth2Token()
    {
        return OwnerPage.AcquireOAuth2Token(this, forceRefresh: true);
    }

    public void PinInspectedCertificate()
    {
        if (!string.IsNullOrWhiteSpace(TlsInspection.LeafSha256Fingerprint))
        {
            ServerOptions.PinnedCertificateSha256 = TlsInspection.LeafSha256Fingerprint;
        }
    }

    public void ClearTlsInspection()
    {
        TlsInspection.Clear();
    }

    public void AddClientCertificate()
    {
        AuthenticationOptions.AddClientCertificate(ClientCertificateSourceType.PemFile);
    }

    public void AddCaCertificate()
    {
        AuthenticationOptions.AddCaCertificate(CaCertificateSourceType.File);
    }

    public void AddWebSocketHeader()
    {
        ServerOptions.AddWebSocketHeader();
    }

    public Task ExportAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        return OwnerPage.ExportItemAsync(this, stream, cancellationToken);
    }
}
