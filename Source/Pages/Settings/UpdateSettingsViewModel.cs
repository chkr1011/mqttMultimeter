using System;
using mqttMultimeter.Services.Updates;
using ReactiveUI;

namespace mqttMultimeter.Pages.Settings;

public sealed class UpdateSettingsViewModel : SettingsSectionViewModel
{
    readonly AppUpdateService _appUpdateService;

    public UpdateSettingsViewModel(AppUpdateService appUpdateService, IAppPackage appPackage)
    {
        ArgumentNullException.ThrowIfNull(appPackage);

        _appUpdateService = appUpdateService ?? throw new ArgumentNullException(nameof(appUpdateService));

        IsPackaged = appPackage.IsPackaged;
    }

    public override string Title => "Updates";

    public bool IsPackaged { get; }

    public bool IsCheckEnabled
    {
        get => _appUpdateService.Settings.IsCheckEnabled;
        set
        {
            _appUpdateService.Settings = _appUpdateService.Settings with { IsCheckEnabled = value };
            this.RaisePropertyChanged();
        }
    }

    /// <summary>
    /// Null while the user has emptied the input field. The last value stays in use then.
    /// </summary>
    public decimal? CheckIntervalHours
    {
        get => (int)_appUpdateService.Settings.CheckInterval.TotalHours;
        set
        {
            if (value == null)
            {
                return;
            }

            _appUpdateService.Settings = _appUpdateService.Settings with { CheckIntervalHours = (int)Math.Round(value.Value, MidpointRounding.AwayFromZero) };
            this.RaisePropertyChanged();
        }
    }
}
