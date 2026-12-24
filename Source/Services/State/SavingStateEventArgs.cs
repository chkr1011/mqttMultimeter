using System;

namespace mqttMultimeter.Services.State;

public sealed class SavingStateEventArgs(StateService stateService) : EventArgs
{
    public StateService StateService { get; } = stateService ?? throw new ArgumentNullException(nameof(stateService));
}