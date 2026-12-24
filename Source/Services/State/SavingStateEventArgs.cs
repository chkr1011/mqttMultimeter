using System;

namespace mqttMultimeter.Services.State;

public sealed class SavingStateEventArgs : EventArgs
{
    public SavingStateEventArgs(IStateService stateService)
    {
        StateService = stateService ?? throw new ArgumentNullException(nameof(stateService));
    }

    public IStateService StateService { get; }
}