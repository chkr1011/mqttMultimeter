using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class WebSocketHeaderItemViewModel : BaseViewModel
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Value
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsSecret
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool SaveSecretValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
