namespace mqttMultimeter.Services.State;

public sealed class SavingStateEventArgs(IStateService stateService) : EventArgs
{
    public IStateService StateService { get; } = stateService ?? throw new ArgumentNullException(nameof(stateService));
}