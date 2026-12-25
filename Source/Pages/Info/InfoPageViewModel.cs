using Avalonia.Controls;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Updates;
using MQTTnet;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Info;

public sealed class InfoPageViewModel : BasePageViewModel
{
    readonly AppUpdateService _appUpdateService;

    public InfoPageViewModel(AppUpdateService appUpdateService)
    {
        _appUpdateService = appUpdateService ?? throw new ArgumentNullException(nameof(appUpdateService));

        CurrentAppVersion = appUpdateService.CurrentVersionDisplay;
        MqttNetVersion = typeof(MqttClient).Assembly.GetName().Version?.ToString() ?? "<unknown>";
        DotNetVersion = Environment.Version.ToString();
        AvaloniaVersion = typeof(Label).Assembly.GetName().Version?.ToString() ?? "<unknown>";

        UpdateStatusFromService();
        _appUpdateService.UpdateCheckCompleted += OnUpdateCheckCompleted;
    }

    public event EventHandler? ShowUpdateDialogRequested;

    public string AvaloniaVersion { get; }

    public string CurrentAppVersion { get; }

    public string DotNetVersion { get; }

    public bool IsUpdateAvailable
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string LatestAppVersion
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string MqttNetVersion { get; }

    public void OpenReleasesUrl()
    {
        _appUpdateService.OpenReleasesUrl();
    }

    public void HandleLatestVersionClicked()
    {
        if (IsUpdateAvailable)
        {
            ShowUpdateDialogRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            OpenReleasesUrl();
        }
    }

    void OnUpdateCheckCompleted(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(UpdateStatusFromService);
    }

    void UpdateStatusFromService()
    {
        LatestAppVersion = _appUpdateService.LatestVersionDisplay ?? _appUpdateService.LatestVersion?.ToString() ?? string.Empty;
        IsUpdateAvailable = _appUpdateService.IsUpdateAvailable;
    }
}
