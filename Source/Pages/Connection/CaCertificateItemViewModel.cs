using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Tls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class CaCertificateItemViewModel : BaseViewModel
{
    EnumViewModel<CaCertificateSourceType> _selectedSourceType;

    public CaCertificateItemViewModel()
    {
        SourceTypes.Add(new EnumViewModel<CaCertificateSourceType>("File (.pem / .crt / .cer)", CaCertificateSourceType.File));
        SourceTypes.Add(new EnumViewModel<CaCertificateSourceType>("Inline PEM Chain", CaCertificateSourceType.InlinePem));
        _selectedSourceType = SourceTypes[0];
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public string DisplayName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Custom CA Chain";

    public bool IsEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public ObservableCollection<EnumViewModel<CaCertificateSourceType>> SourceTypes { get; } = [];

    public EnumViewModel<CaCertificateSourceType> SelectedSourceType
    {
        get => _selectedSourceType;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedSourceType, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsFileMode));
            this.RaisePropertyChanged(nameof(IsInlinePemMode));
        }
    }

    public bool IsFileMode => SelectedSourceType.Value == CaCertificateSourceType.File;

    public bool IsInlinePemMode => SelectedSourceType.Value == CaCertificateSourceType.InlinePem;

    public string FilePath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string PemContent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public CaCertificateConfig ToConfig() => new(
        Id: Id,
        DisplayName: DisplayName,
        SourceType: SelectedSourceType.Value,
        FilePath: FilePath,
        PemContent: PemContent,
        IsEnabled: IsEnabled);
}
