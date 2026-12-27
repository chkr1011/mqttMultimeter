using System.Reactive.Linq;
using Avalonia.Threading;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using MQTTnet;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Main;

public sealed class MainViewModel : BaseViewModel
{
    readonly IMqttClientService _mqttClientService;
    readonly ThemeService _themeService;
    readonly AppUpdateService _appUpdateService;
    readonly Queue<object> _pendingOverlays = new();

    DispatcherTimer? _counterTimer;
    bool _hasShownStartupUpdateDialog;
    UpdateAvailableViewModel? _activeUpdateDialog;

    public MainViewModel(ConnectionPageViewModel connectionPage,
        PublishPageViewModel publishPage,
        SubscriptionsPageViewModel subscriptionsPage,
        ScriptsPageViewModel scriptsPage,
        InflightPageViewModel inflightPage,
        TopicExplorerPageViewModel topicExplorerPage,
        BrokerDashboardPageViewModel brokerDashboardPage,
        PacketInspectorPageViewModel packetInspectorPage,
        InfoPageViewModel infoPage,
        LogPageViewModel logPage,
        SettingsPageViewModel settingsPage,
        IMqttClientService mqttClientService,
        ThemeService themeService,
        AppUpdateService appUpdateService)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _appUpdateService = appUpdateService ?? throw new ArgumentNullException(nameof(appUpdateService));

        ConnectionPage = AttachEvents(connectionPage);
        PublishPage = AttachEvents(publishPage);
        SubscriptionsPage = AttachEvents(subscriptionsPage);
        ScriptsPage = AttachEvents(scriptsPage);
        InflightPage = AttachEvents(inflightPage);
        TopicExplorerPage = AttachEvents(topicExplorerPage);
        BrokerDashboardPage = AttachEvents(brokerDashboardPage);
        PacketInspectorPage = AttachEvents(packetInspectorPage);
        InfoPage = AttachEvents(infoPage);
        LogPage = AttachEvents(logPage);
        SettingsPage = AttachEvents(settingsPage);

        InflightPage.RepeatMessageRequested += item => PublishPage.RepeatMessage(item);
        topicExplorerPage.RepeatMessageRequested += item => PublishPage.RepeatMessage(item);
        topicExplorerPage.QuickPublishRequested += (topic, payload) => PublishPage.QuickPublish(topic, payload);

        // Update counters at the same frequency as the message batch buffer.
        // The observable is created on connect and disposed on disconnect.
        _mqttClientService.MessageStreamConnected += OnCounterStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnCounterStreamDisconnected;

        _themeService.ThemeChanged += OnThemeChanged;
        _appUpdateService.UpdateCheckCompleted += OnUpdateCheckCompleted;
        InfoPage.ShowUpdateDialogRequested += OnShowUpdateDialogRequested;
        SettingsPage.ShowUpdateDialogRequested += OnShowUpdateDialogRequested;

        ToggleConnectionCommand = ReactiveCommand.CreateFromTask(ToggleConnectionAsync);
        ToggleThemeCommand = ReactiveCommand.Create(_themeService.ToggleTheme);
    }

    public event EventHandler? ActivatePageRequested;

    public ReactiveCommand<RxVoid, RxVoid> ToggleConnectionCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> ToggleThemeCommand { get; }

    public bool IsDarkTheme => _themeService.IsDarkTheme;

    public string ThemeToggleTooltip => IsDarkTheme ? "Switch to Light theme" : "Switch to Dark theme";

    public ConnectionPageViewModel ConnectionPage { get; }

    public long ReceivedCounter
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long NotifiedCounter
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long BufferedCounter
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public long DroppedCounter
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool ShowDroppedCounter
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasDroppedMessages
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public InflightPageViewModel InflightPage { get; }

    public InfoPageViewModel InfoPage { get; }

    public LogPageViewModel LogPage { get; }

    public SettingsPageViewModel SettingsPage { get; }

    public object? OverlayContent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public PacketInspectorPageViewModel PacketInspectorPage { get; }

    public PublishPageViewModel PublishPage { get; }

    public ScriptsPageViewModel ScriptsPage { get; }

    public SubscriptionsPageViewModel SubscriptionsPage { get; }

    public TopicExplorerPageViewModel TopicExplorerPage { get; }

    public BrokerDashboardPageViewModel BrokerDashboardPage { get; }

    TPage AttachEvents<TPage>(TPage page) where TPage : BasePageViewModel
    {
        page.ActivationRequested += (_, __) => ActivatePageRequested?.Invoke(page, EventArgs.Empty);
        return page;
    }

    void OnCounterStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        if (_counterTimer is not null)
        {
            _counterTimer.Tick -= OnCounterTimerTick;
            _counterTimer.Stop();
        }

        _counterTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(args.CounterUpdateMs)
        };
        _counterTimer.Tick += OnCounterTimerTick;
        _counterTimer.Start();
    }

    void OnCounterStreamDisconnected()
    {
        if (_counterTimer is not null)
        {
            _counterTimer.Tick -= OnCounterTimerTick;
            _counterTimer.Stop();
            _counterTimer = null;
        }

        // Final update to flush the last counter values.
        UpdateCounter();
    }

    void OnCounterTimerTick(object? sender, EventArgs e) => UpdateCounter();

    void OnThemeChanged(object? sender, EventArgs e)
    {
        this.RaisePropertyChanged(nameof(IsDarkTheme));
        this.RaisePropertyChanged(nameof(ThemeToggleTooltip));
    }

    void UpdateCounter()
    {
        ReceivedCounter = _mqttClientService.ReceivedMessagesCount;
        NotifiedCounter = _mqttClientService.NotifiedMessagesCount;
        BufferedCounter = _mqttClientService.BufferedMessagesCount;
        DroppedCounter = _mqttClientService.DroppedMessagesCount;
        HasDroppedMessages = DroppedCounter > 0;
        ShowDroppedCounter = _mqttClientService.IsDroppingMessagesOnOverload;
    }

    public void ShowOverlay(object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (OverlayContent is null)
        {
            OverlayContent = content;
            return;
        }

        if (ReferenceEquals(OverlayContent, content) || _pendingOverlays.Contains(content))
        {
            return;
        }

        _pendingOverlays.Enqueue(content);
    }

    public void CloseOverlay(object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (ReferenceEquals(OverlayContent, content))
        {
            OverlayContent = _pendingOverlays.Count > 0 ? _pendingOverlays.Dequeue() : null;
            return;
        }

        if (_pendingOverlays.Count == 0)
        {
            return;
        }

        var remaining = _pendingOverlays.Where(item => !ReferenceEquals(item, content)).ToList();
        _pendingOverlays.Clear();
        foreach (var item in remaining)
        {
            _pendingOverlays.Enqueue(item);
        }
    }

    public void ShowUpdateAvailableDialog()
    {
        if (!_appUpdateService.IsUpdateAvailable || _activeUpdateDialog is not null)
        {
            return;
        }

        var latestVersion = _appUpdateService.LatestVersionDisplay
            ?? _appUpdateService.LatestVersion?.ToString()
            ?? string.Empty;

        var dialog = new UpdateAvailableViewModel(
            _appUpdateService.CurrentVersionDisplay,
            latestVersion,
            _appUpdateService.PendingReleases,
            _appUpdateService.OpenDownloadPage);

        dialog.CloseRequested += (_, _) =>
        {
            if (ReferenceEquals(_activeUpdateDialog, dialog))
            {
                _activeUpdateDialog = null;
            }

            CloseOverlay(dialog);
        };

        _activeUpdateDialog = dialog;
        ShowOverlay(dialog);
    }

    void OnUpdateCheckCompleted(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            if (!_appUpdateService.IsAutomaticUpdateCheckEnabled || !_appUpdateService.IsUpdateAvailable || _hasShownStartupUpdateDialog)
            {
                return;
            }

            _hasShownStartupUpdateDialog = true;
            ShowUpdateAvailableDialog();
        });
    }

    void OnShowUpdateDialogRequested(object? sender, EventArgs e)
    {
        ShowUpdateAvailableDialog();
    }

    public async Task ToggleConnectionAsync()
    {
        var selectedItem = ConnectionPage.Items.SelectedItem;
        if (selectedItem == null || ConnectionPage.IsConnecting)
        {
            return;
        }

        if (ConnectionPage.IsConnected)
        {
            await selectedItem.Disconnect().ConfigureAwait(true);
        }
        else
        {
            await selectedItem.Connect().ConfigureAwait(true);
        }
    }
}