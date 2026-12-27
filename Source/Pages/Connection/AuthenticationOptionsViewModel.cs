using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class AuthenticationOptionsViewModel : BaseViewModel
{
    EnumViewModel<EnhancedAuthenticationMode> _selectedEnhancedAuthenticationMode;

    public AuthenticationOptionsViewModel()
    {
        foreach (var mode in Enum.GetValues<EnhancedAuthenticationMode>())
        {
            EnhancedAuthenticationModes.Add(new EnumViewModel<EnhancedAuthenticationMode>(
                EnhancedAuthenticationModeInfo.GetDisplayName(mode),
                mode));
        }

        _selectedEnhancedAuthenticationMode = EnhancedAuthenticationModes[0];

        ClientCertificates.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasClientCertificates));
            this.RaisePropertyChanged(nameof(ClientCertificatesCount));
        };

        CaCertificates.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasCaCertificates));
            this.RaisePropertyChanged(nameof(CaCertificatesCount));
        };
    }

    public string UserName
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

    public ObservableCollection<EnumViewModel<EnhancedAuthenticationMode>> EnhancedAuthenticationModes { get; } = [];

    public EnumViewModel<EnhancedAuthenticationMode> SelectedEnhancedAuthenticationMode
    {
        get => _selectedEnhancedAuthenticationMode;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedEnhancedAuthenticationMode, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsCustomEnhancedAuth));
            this.RaisePropertyChanged(nameof(IsBuiltInEnhancedAuth));
            this.RaisePropertyChanged(nameof(IsScramAuth));
            this.RaisePropertyChanged(nameof(IsKerberosAuth));
            this.RaisePropertyChanged(nameof(IsAuthorizationIdVisible));
            this.RaisePropertyChanged(nameof(IsMethodNameVisible));
            this.RaisePropertyChanged(nameof(DefaultMethodNamePlaceholder));
        }
    }

    public bool IsCustomEnhancedAuth => SelectedEnhancedAuthenticationMode.Value == EnhancedAuthenticationMode.Custom;

    public bool IsBuiltInEnhancedAuth =>
        SelectedEnhancedAuthenticationMode.Value is not EnhancedAuthenticationMode.None
            and not EnhancedAuthenticationMode.Custom;

    public bool IsScramAuth =>
        SelectedEnhancedAuthenticationMode.Value is EnhancedAuthenticationMode.ScramSha256
            or EnhancedAuthenticationMode.ScramSha512
            or EnhancedAuthenticationMode.ScramSha1;

    public bool IsKerberosAuth =>
        SelectedEnhancedAuthenticationMode.Value is EnhancedAuthenticationMode.KerberosGs2
            or EnhancedAuthenticationMode.KerberosGssapi;

    public bool IsAuthorizationIdVisible =>
        SelectedEnhancedAuthenticationMode.Value is EnhancedAuthenticationMode.ScramSha256
            or EnhancedAuthenticationMode.ScramSha512
            or EnhancedAuthenticationMode.ScramSha1
            or EnhancedAuthenticationMode.KerberosGs2
            or EnhancedAuthenticationMode.KerberosGssapi
            or EnhancedAuthenticationMode.OAuthBearer
            or EnhancedAuthenticationMode.SaslPlain
            or EnhancedAuthenticationMode.SaslExternal;

    public bool IsMethodNameVisible => SelectedEnhancedAuthenticationMode.Value != EnhancedAuthenticationMode.None;

    public string DefaultMethodNamePlaceholder
    {
        get
        {
            var defaultName = EnhancedAuthenticationModeInfo.GetDefaultMethodName(SelectedEnhancedAuthenticationMode.Value);
            return string.IsNullOrEmpty(defaultName)
                ? "Custom MQTT 5.0 method name"
                : $"Default: {defaultName}";
        }
    }

    public string AuthenticationMethod
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AuthenticationData
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SaveAuthenticationData
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string AuthorizationId
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string KerberosServicePrincipalName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string KerberosDomain
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool KerberosRequireMutualAuthentication
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool KerberosSendInitialTokenInConnect
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string CertificatePath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string CertificatePassword
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SaveCertificatePassword
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<ClientCertificateItemViewModel> ClientCertificates { get; } = [];

    public bool HasClientCertificates => ClientCertificates.Count > 0;

    public int ClientCertificatesCount => ClientCertificates.Count;

    public ObservableCollection<CaCertificateItemViewModel> CaCertificates { get; } = [];

    public bool HasCaCertificates => CaCertificates.Count > 0;

    public int CaCertificatesCount => CaCertificates.Count;

    public OAuth2OptionsViewModel OAuth2 { get; } = new();

    public ClientCertificateItemViewModel AddClientCertificate(ClientCertificateSourceType sourceType = ClientCertificateSourceType.PemFile)
    {
        var item = new ClientCertificateItemViewModel
        {
            DisplayName = $"Client Certificate {ClientCertificates.Count + 1}"
        };
        item.SelectedSourceType = item.SourceTypes.FirstOrDefault(s => s.Value == sourceType) ?? item.SourceTypes[0];
        ClientCertificates.Add(item);
        return item;
    }

    public void RemoveClientCertificate(ClientCertificateItemViewModel? item)
    {
        if (item is not null)
        {
            ClientCertificates.Remove(item);
        }
    }

    public CaCertificateItemViewModel AddCaCertificate(CaCertificateSourceType sourceType = CaCertificateSourceType.File)
    {
        var item = new CaCertificateItemViewModel
        {
            DisplayName = $"CA Chain {CaCertificates.Count + 1}"
        };
        item.SelectedSourceType = item.SourceTypes.FirstOrDefault(s => s.Value == sourceType) ?? item.SourceTypes[0];
        CaCertificates.Add(item);
        return item;
    }

    public void RemoveCaCertificate(CaCertificateItemViewModel? item)
    {
        if (item is not null)
        {
            CaCertificates.Remove(item);
        }
    }

    public void SelectEnhancedAuthenticationMode(EnhancedAuthenticationMode mode)
    {
        SelectedEnhancedAuthenticationMode =
            EnhancedAuthenticationModes.FirstOrDefault(m => m.Value == mode) ?? EnhancedAuthenticationModes[0];
    }

    public IReadOnlyList<ClientCertificateConfig> BuildClientCertificateConfigs(Func<string, string> resolveSecret)
    {
        var configs = new List<ClientCertificateConfig>();

        foreach (var item in ClientCertificates)
        {
            configs.Add(item.ToConfig(resolveSecret));
        }

        // Preserve backward compatibility with legacy single CertificatePath/CertificatePassword properties.
        if (configs.Count == 0 && !string.IsNullOrWhiteSpace(CertificatePath))
        {
            configs.Add(new ClientCertificateConfig(
                Id: Guid.Empty,
                DisplayName: Path.GetFileName(CertificatePath),
                SourceType: ClientCertificateSourceType.Pkcs12File,
                CertificatePath: CertificatePath,
                PrivateKeyPath: string.Empty,
                ChainPath: string.Empty,
                CertificatePem: string.Empty,
                PrivateKeyPem: string.Empty,
                Password: resolveSecret(CertificatePassword),
                StoreLocation: System.Security.Cryptography.X509Certificates.StoreLocation.CurrentUser,
                StoreThumbprint: string.Empty,
                IsEnabled: true));
        }

        return configs;
    }

    public IReadOnlyList<CaCertificateConfig> BuildCaCertificateConfigs()
    {
        return CaCertificates.Select(static c => c.ToConfig()).ToList();
    }
}
