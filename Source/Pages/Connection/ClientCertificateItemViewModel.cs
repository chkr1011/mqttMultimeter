using System.Collections.ObjectModel;
using System.Security.Cryptography.X509Certificates;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Tls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ClientCertificateItemViewModel : BaseViewModel
{
    EnumViewModel<ClientCertificateSourceType> _selectedSourceType;
    EnumViewModel<StoreLocation> _selectedStoreLocation;

    public ClientCertificateItemViewModel()
    {
        SourceTypes.Add(new EnumViewModel<ClientCertificateSourceType>("PKCS#12 (.pfx / .p12)", ClientCertificateSourceType.Pkcs12File));
        SourceTypes.Add(new EnumViewModel<ClientCertificateSourceType>("PEM Files (Cert / Chain + Key)", ClientCertificateSourceType.PemFile));
        SourceTypes.Add(new EnumViewModel<ClientCertificateSourceType>("Inline PEM (Paste Cert / Chain + Key)", ClientCertificateSourceType.PemInline));
        SourceTypes.Add(new EnumViewModel<ClientCertificateSourceType>("OS Certificate Store", ClientCertificateSourceType.OsCertificateStore));
        _selectedSourceType = SourceTypes[0];

        StoreLocations.Add(new EnumViewModel<StoreLocation>("Current User", StoreLocation.CurrentUser));
        StoreLocations.Add(new EnumViewModel<StoreLocation>("Local Machine", StoreLocation.LocalMachine));
        _selectedStoreLocation = StoreLocations[0];
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public string DisplayName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Client Certificate";

    public bool IsEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public ObservableCollection<EnumViewModel<ClientCertificateSourceType>> SourceTypes { get; } = [];

    public EnumViewModel<ClientCertificateSourceType> SelectedSourceType
    {
        get => _selectedSourceType;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedSourceType, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsPkcs12Mode));
            this.RaisePropertyChanged(nameof(IsPemFileMode));
            this.RaisePropertyChanged(nameof(IsPemInlineMode));
            this.RaisePropertyChanged(nameof(IsOsStoreMode));
            this.RaisePropertyChanged(nameof(IsPasswordVisible));
            this.RaisePropertyChanged(nameof(IsChainFileVisible));
        }
    }

    public bool IsPkcs12Mode => SelectedSourceType.Value == ClientCertificateSourceType.Pkcs12File;

    public bool IsPemFileMode => SelectedSourceType.Value == ClientCertificateSourceType.PemFile;

    public bool IsPemInlineMode => SelectedSourceType.Value == ClientCertificateSourceType.PemInline;

    public bool IsOsStoreMode => SelectedSourceType.Value == ClientCertificateSourceType.OsCertificateStore;

    public bool IsPasswordVisible => SelectedSourceType.Value != ClientCertificateSourceType.OsCertificateStore;

    public bool IsChainFileVisible => SelectedSourceType.Value is ClientCertificateSourceType.Pkcs12File
        or ClientCertificateSourceType.PemFile
        or ClientCertificateSourceType.OsCertificateStore;

    public string CertificatePath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string PrivateKeyPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ChainPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string CertificatePem
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string PrivateKeyPem
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Password
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SavePassword
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<EnumViewModel<StoreLocation>> StoreLocations { get; } = [];

    public EnumViewModel<StoreLocation> SelectedStoreLocation
    {
        get => _selectedStoreLocation;
        set => this.RaiseAndSetIfChanged(ref _selectedStoreLocation, value);
    }

    public string StoreThumbprint
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string StoreSubject
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<OsStoreCertificateSummary> AvailableStoreCertificates { get; } = [];

    public OsStoreCertificateSummary? SelectedStoreCertificate
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            if (value is not null)
            {
                StoreThumbprint = value.Thumbprint;
                StoreSubject = value.Subject;
                if (string.IsNullOrWhiteSpace(DisplayName) || DisplayName == "Client Certificate")
                {
                    DisplayName = OsStoreCertificateSummary.ExtractCommonName(value.Subject);
                }
            }
        }
    }

    public void RefreshOsStoreCertificates()
    {
        AvailableStoreCertificates.Clear();
        foreach (var cert in CertificateBundleLoader.ListOsStoreCertificates(SelectedStoreLocation.Value))
        {
            AvailableStoreCertificates.Add(cert);
        }

        if (!string.IsNullOrWhiteSpace(StoreThumbprint))
        {
            SelectedStoreCertificate = AvailableStoreCertificates.FirstOrDefault(c =>
                string.Equals(c.Thumbprint, StoreThumbprint, StringComparison.OrdinalIgnoreCase));
        }
    }

    public ClientCertificateConfig ToConfig(Func<string, string> resolveSecret) => new(
        Id: Id,
        DisplayName: DisplayName,
        SourceType: SelectedSourceType.Value,
        CertificatePath: CertificatePath,
        PrivateKeyPath: PrivateKeyPath,
        ChainPath: ChainPath,
        CertificatePem: CertificatePem,
        PrivateKeyPem: resolveSecret(PrivateKeyPem),
        Password: resolveSecret(Password),
        StoreLocation: SelectedStoreLocation.Value,
        StoreThumbprint: StoreThumbprint,
        IsEnabled: IsEnabled);
}
