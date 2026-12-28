using Avalonia.Styling;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Sidebar;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using mqttMultimeter.Text;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Settings;

public sealed class SettingsPageViewModel : BasePageViewModel
{
    public const int AppearanceCategoryIndex = 0;
    public const int UpdatesCategoryIndex = 1;

    readonly ThemeService _themeService;
    readonly SidebarService _sidebarService;
    readonly AppUpdateService _appUpdateService;

    public SettingsPageViewModel(ThemeService themeService, SidebarService sidebarService, AppUpdateService appUpdateService)
    {
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _sidebarService = sidebarService ?? throw new ArgumentNullException(nameof(sidebarService));
        _appUpdateService = appUpdateService ?? throw new ArgumentNullException(nameof(appUpdateService));

        CurrentAppVersion = VersionDisplayFormatter.FormatWithPrefix(_appUpdateService.CurrentVersionDisplay);

        _themeService.ThemeChanged += OnThemeChanged;
        _sidebarService.ExpandedChanged += OnSidebarExpandedChanged;
        _appUpdateService.UpdateCheckCompleted += OnUpdateStateChanged;
        _appUpdateService.SettingsChanged += OnUpdateStateChanged;

        CheckForUpdatesCommand = ReactiveCommand.CreateFromTask(CheckForUpdatesAsync);
        OpenUpdateDialogCommand = ReactiveCommand.Create(OpenUpdateDialog);

        RefreshUpdateStatus();
    }

    public event EventHandler? ShowUpdateDialogRequested;

    public int SelectedCategoryIndex
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsAppearanceSelected));
            this.RaisePropertyChanged(nameof(IsUpdatesSelected));
        }
    } = AppearanceCategoryIndex;

    public bool IsAppearanceSelected => SelectedCategoryIndex == AppearanceCategoryIndex;

    public bool IsUpdatesSelected => SelectedCategoryIndex == UpdatesCategoryIndex;

    public bool IsDarkTheme
    {
        get => _themeService.IsDarkTheme;
        set
        {
            if (value)
            {
                _themeService.SetTheme(ThemeVariant.Dark);
            }
        }
    }

    public bool IsLightTheme
    {
        get => !_themeService.IsDarkTheme;
        set
        {
            if (value)
            {
                _themeService.SetTheme(ThemeVariant.Light);
            }
        }
    }

    public bool IsSidebarCompact
    {
        get => !_sidebarService.IsExpanded;
        set
        {
            if (value)
            {
                _sidebarService.SetExpanded(false);
            }
        }
    }

    public bool IsSidebarExpanded
    {
        get => _sidebarService.IsExpanded;
        set
        {
            if (value)
            {
                _sidebarService.SetExpanded(true);
            }
        }
    }

    public bool IsAutomaticUpdateCheckVisible => !_appUpdateService.IsUpdateCheckExternallyDisabled;

    public bool CheckForUpdatesOnStartup
    {
        get => _appUpdateService.IsAutomaticUpdateCheckEnabled;
        set
        {
            if (_appUpdateService.IsAutomaticUpdateCheckEnabled == value)
            {
                return;
            }

            _appUpdateService.SetAutomaticUpdateCheckEnabled(value);
            this.RaisePropertyChanged();
            RefreshUpdateStatus();
        }
    }

    public string CurrentAppVersion { get; }

    public bool IsCheckingForUpdates
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RefreshUpdateStatus();
        }
    }

    public bool IsUpdateAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string UpdateStatusText
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUpdateStatus));
        }
    } = string.Empty;

    public bool HasUpdateStatus => !string.IsNullOrEmpty(UpdateStatusText);

    public ReactiveCommand<RxVoid, RxVoid> CheckForUpdatesCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> OpenUpdateDialogCommand { get; }

    public async Task CheckForUpdatesAsync()
    {
        if (IsCheckingForUpdates)
        {
            return;
        }

        IsCheckingForUpdates = true;
        try
        {
            await _appUpdateService.CheckForUpdatesAsync().ConfigureAwait(false);
        }
        finally
        {
            RxSchedulers.MainThreadScheduler.Schedule(() =>
            {
                IsCheckingForUpdates = false;
                RefreshUpdateStatus();
            });
        }
    }

    void OpenUpdateDialog()
    {
        if (IsUpdateAvailable)
        {
            ShowUpdateDialogRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    void OnThemeChanged(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            this.RaisePropertyChanged(nameof(IsDarkTheme));
            this.RaisePropertyChanged(nameof(IsLightTheme));
        });
    }

    void OnSidebarExpandedChanged(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            this.RaisePropertyChanged(nameof(IsSidebarCompact));
            this.RaisePropertyChanged(nameof(IsSidebarExpanded));
        });
    }

    void OnUpdateStateChanged(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            this.RaisePropertyChanged(nameof(CheckForUpdatesOnStartup));
            RefreshUpdateStatus();
        });
    }

    void RefreshUpdateStatus()
    {
        IsUpdateAvailable = _appUpdateService.IsUpdateAvailable;

        if (IsCheckingForUpdates)
        {
            UpdateStatusText = "Checking GitHub for updates...";
        }
        else if (_appUpdateService.IsUpdateAvailable)
        {
            var latest = _appUpdateService.LatestVersionDisplay
                ?? _appUpdateService.LatestVersion?.ToString()
                ?? string.Empty;
            UpdateStatusText = $"Update available ({VersionDisplayFormatter.FormatWithPrefix(latest)}).";
        }
        else if (_appUpdateService.HasCompletedUpdateCheck)
        {
            UpdateStatusText = "You are using the latest version.";
        }
        else if (_appUpdateService.IsUpdateCheckExternallyDisabled)
        {
            UpdateStatusText = string.Empty;
        }
        else if (!_appUpdateService.IsAutomaticUpdateCheckEnabled)
        {
            UpdateStatusText = "Automatic update checks are disabled.";
        }
        else
        {
            UpdateStatusText = "Waiting for startup update check...";
        }
    }
}
