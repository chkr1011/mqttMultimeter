using System;
using ReactiveUI;

namespace mqttMultimeter.Common;

public abstract class BasePageViewModel : BaseViewModel
{
    public event EventHandler? ActivationRequested;

    public object? OverlayContent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void RequestActivation()
    {
        ActivationRequested?.Invoke(this, EventArgs.Empty);
    }
}