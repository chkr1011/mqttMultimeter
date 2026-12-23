using System;
using Avalonia;
using Avalonia.Styling;
using mqttMultimeter.Services.State;

namespace mqttMultimeter.Services.Theme;

public sealed class ThemeService
{
    public ThemeService(IStateService stateService)
    {
        ArgumentNullException.ThrowIfNull(stateService);

        stateService.Saving += SaveState;
        LoadState(stateService);
    }

    public event EventHandler? ThemeChanged;

    public ThemeVariant CurrentTheme { get; private set; } = ThemeVariant.Dark;

    public bool IsDarkTheme => CurrentTheme == ThemeVariant.Dark;

    public void ApplyTheme()
    {
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = CurrentTheme;
        }
    }

    public void SetTheme(ThemeVariant themeVariant)
    {
        ArgumentNullException.ThrowIfNull(themeVariant);

        var normalized = themeVariant == ThemeVariant.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        if (CurrentTheme == normalized)
        {
            ApplyTheme();
            return;
        }

        CurrentTheme = normalized;
        ApplyTheme();
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleTheme()
    {
        SetTheme(IsDarkTheme ? ThemeVariant.Light : ThemeVariant.Dark);
    }

    void LoadState(IStateService stateService)
    {
        if (stateService.TryGet<ThemeState>(ThemeState.Key, out var state) &&
            string.Equals(state?.Variant, "Light", StringComparison.OrdinalIgnoreCase))
        {
            CurrentTheme = ThemeVariant.Light;
        }
        else
        {
            CurrentTheme = ThemeVariant.Dark;
        }
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        var state = new ThemeState
        {
            Variant = IsDarkTheme ? "Dark" : "Light"
        };

        eventArgs.StateService.Set(ThemeState.Key, state);
    }
}
