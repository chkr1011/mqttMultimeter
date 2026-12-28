using mqttMultimeter.Services.State;

namespace mqttMultimeter.Services.Sidebar;

public sealed class SidebarService
{
    public SidebarService(IStateService stateService)
    {
        ArgumentNullException.ThrowIfNull(stateService);

        stateService.Saving += SaveState;
        LoadState(stateService);
    }

    public event EventHandler? ExpandedChanged;

    public bool IsExpanded { get; private set; }

    public void SetExpanded(bool isExpanded)
    {
        if (IsExpanded == isExpanded)
        {
            return;
        }

        IsExpanded = isExpanded;
        ExpandedChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleExpanded()
    {
        SetExpanded(!IsExpanded);
    }

    void LoadState(IStateService stateService)
    {
        if (stateService.TryGet<SidebarState>(SidebarState.Key, out var state) && state is not null)
        {
            IsExpanded = state.IsExpanded;
        }
        else
        {
            IsExpanded = false;
        }
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        eventArgs.StateService.Set(SidebarState.Key, new SidebarState
        {
            IsExpanded = IsExpanded
        });
    }
}
