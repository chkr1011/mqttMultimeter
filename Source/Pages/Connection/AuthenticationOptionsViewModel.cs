using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class AuthenticationOptionsViewModel : BaseViewModel
{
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
}
