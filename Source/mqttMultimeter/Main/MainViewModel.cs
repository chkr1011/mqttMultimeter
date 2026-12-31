using Avalonia.Threading;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Pages.TrafficProfiler;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Sidebar;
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
    readonly SidebarService _sidebarService;
    readonly ThemeService _themeService;
    readonly AppUpdateService _appUpdateService;
    readonly OverlayQueueController _overlayQueue = new();

    DispatcherTimer? _counterTimer;
    bool _hasShownStartupUpdateDialog;
    UpdateAvailableViewModel? _activeUpdateDialog;

    public MainViewModel(ConnectionPageViewModel connectionPage,
        PublishPageViewModel publishPage,
        SubscriptionsPageViewModel subscriptionsPage,
        ScriptsPageViewModel scriptsPage,
        InflightPageViewModel inflightPage,
        TopicExplorerPageViewModel topicExplorerPage,
        PayloadChartsPageViewModel payloadChartsPage,
        BrokerDashboardPageViewModel brokerDashboardPage,
        TrafficProfilerPageViewModel trafficProfilerPage,
        PacketInspectorPageViewModel packetInspectorPage,
        InfoPageViewModel infoPage,
        LogPageViewModel logPage,
        SettingsPageViewModel settingsPage,
        IMqttClientService mqttClientService,
        SidebarService sidebarService,
        ThemeService themeService,
        AppUpdateService appUpdateService)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _sidebarService = sidebarService ?? throw new ArgumentNullException(nameof(sidebarService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _appUpdateService = appUpdateService ?? throw new ArgumentNullException(nameof(appUpdateService));

        ConnectionPage = AttachEvents(connectionPage);
        PublishPage = AttachEvents(publishPage);
        SubscriptionsPage = AttachEvents(subscriptionsPage);
        ScriptsPage = AttachEvents(scriptsPage);
        InflightPage = AttachEvents(inflightPage);
        TopicExplorerPage = AttachEvents(topicExplorerPage);
        PayloadChartsPage = AttachEvents(payloadChartsPage);
        BrokerDashboardPage = AttachEvents(brokerDashboardPage);
        TrafficProfilerPage = AttachEvents(trafficProfilerPage);
        PacketInspectorPage = AttachEvents(packetInspectorPage);
        InfoPage = AttachEvents(infoPage);
        LogPage = AttachEvents(logPage);
        SettingsPage = AttachEvents(settingsPage);

        SelectedPage = ConnectionPage;

        InflightPage.RepeatMessageRequested += item => PublishPage.RepeatMessage(item);
        InflightPage.TargetChartOptionsProvider = PayloadChartsPage.GetTargetChartOptions;
        InflightPage.PlotPayloadRequested += req => PayloadChartsPage.PlotTopic(req);
        topicExplorerPage.RepeatMessageRequested += item => PublishPage.RepeatMessage(item);
        topicExplorerPage.QuickPublishRequested += (topic, payload) => PublishPage.QuickPublish(topic, payload);
        topicExplorerPage.TargetChartOptionsProvider = PayloadChartsPage.GetTargetChartOptions;
        topicExplorerPage.PlotPayloadRequested += req => PayloadChartsPage.PlotTopic(req);
        PayloadChartsPage.KnownTopicsProvider = topicExplorerPage.GetKnownTopics;
        PayloadChartsPage.TopicPayloadSnapshotProvider = topicExplorerPage.TryGetTopicPayloadSnapshot;
        PayloadChartsPage.RepeatMessageRequested += item => PublishPage.RepeatMessage(item);
        TrafficProfilerPage.NavigateToTopicExplorerRequested += topic => TopicExplorerPage.NavigateToTopic(topic);
        TrafficProfilerPage.NavigateToInflightRequested += topic => InflightPage.NavigateToTopic(topic);

        // Update counters at the same frequency as the message batch buffer.
        // The observable is created on connect and disposed on disconnect.
        _mqttClientService.MessageStreamConnected += OnCounterStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnCounterStreamDisconnected;

        _sidebarService.ExpandedChanged += OnSidebarExpandedChanged;
        _themeService.ThemeChanged += OnThemeChanged;
        _appUpdateService.UpdateCheckCompleted += OnUpdateCheckCompleted;
        _overlayQueue.CurrentContentChanged += (_, _) => OverlayContent = _overlayQueue.CurrentContent;
        ConnectionPage.PropertyChanged += OnConnectionPagePropertyChanged;
        InfoPage.ShowUpdateDialogRequested += OnShowUpdateDialogRequested;
        SettingsPage.ShowUpdateDialogRequested += OnShowUpdateDialogRequested;

        SelectPageCommand = ReactiveCommand.Create<BasePageViewModel>(SelectPage);
        ToggleSidebarCommand = ReactiveCommand.Create(_sidebarService.ToggleExpanded);
        ToggleConnectionCommand = ReactiveCommand.CreateFromTask(ToggleConnectionAsync);
        ToggleThemeCommand = ReactiveCommand.Create(_themeService.ToggleTheme);
    }

    public event EventHandler? ActivatePageRequested;

    public ReactiveCommand<BasePageViewModel, RxVoid> SelectPageCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> ToggleSidebarCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> ToggleConnectionCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> ToggleThemeCommand { get; }

    public bool IsSidebarExpanded
    {
        get => _sidebarService.IsExpanded;
        set => _sidebarService.SetExpanded(value);
    }

    public BasePageViewModel SelectedPage
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (ReferenceEquals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifySelectedPageFlagsChanged();
        }
    }

    public bool IsConnectionPageSelected => ReferenceEquals(SelectedPage, ConnectionPage);

    public bool IsPublishPageSelected => ReferenceEquals(SelectedPage, PublishPage);

    public bool IsSubscriptionsPageSelected => ReferenceEquals(SelectedPage, SubscriptionsPage);

    public bool IsInflightPageSelected => ReferenceEquals(SelectedPage, InflightPage);

    public bool IsTopicExplorerPageSelected => ReferenceEquals(SelectedPage, TopicExplorerPage);

    public bool IsPayloadChartsPageSelected => ReferenceEquals(SelectedPage, PayloadChartsPage);

    public bool IsBrokerDashboardPageSelected => ReferenceEquals(SelectedPage, BrokerDashboardPage);

    public bool IsTrafficProfilerPageSelected => ReferenceEquals(SelectedPage, TrafficProfilerPage);

    public bool IsPacketInspectorPageSelected => ReferenceEquals(SelectedPage, PacketInspectorPage);

    public bool IsScriptsPageSelected => ReferenceEquals(SelectedPage, ScriptsPage);

    public bool IsLogPageSelected => ReferenceEquals(SelectedPage, LogPage);

    public bool IsSettingsPageSelected => ReferenceEquals(SelectedPage, SettingsPage);

    public bool IsInfoPageSelected => ReferenceEquals(SelectedPage, InfoPage);

    public bool IsDarkTheme => _themeService.IsDarkTheme;

    public string WindowTitle => string.IsNullOrWhiteSpace(ConnectionPage.ActiveConnectionName)
        ? "mqttMultimeter"
        : $"{ConnectionPage.ActiveConnectionName} - mqttMultimeter";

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

    public PayloadChartsPageViewModel PayloadChartsPage { get; }

    public BrokerDashboardPageViewModel BrokerDashboardPage { get; }

    public TrafficProfilerPageViewModel TrafficProfilerPage { get; }

    public void SelectPage(BasePageViewModel page)
    {
        ArgumentNullException.ThrowIfNull(page);
        SelectedPage = page;
    }

    TPage AttachEvents<TPage>(TPage page) where TPage : BasePageViewModel
    {
        page.ActivationRequested += (_, __) =>
        {
            SelectedPage = page;
            ActivatePageRequested?.Invoke(page, EventArgs.Empty);
        };
        return page;
    }

    void NotifySelectedPageFlagsChanged()
    {
        this.RaisePropertyChanged(nameof(IsConnectionPageSelected));
        this.RaisePropertyChanged(nameof(IsPublishPageSelected));
        this.RaisePropertyChanged(nameof(IsSubscriptionsPageSelected));
        this.RaisePropertyChanged(nameof(IsInflightPageSelected));
        this.RaisePropertyChanged(nameof(IsTopicExplorerPageSelected));
        this.RaisePropertyChanged(nameof(IsPayloadChartsPageSelected));
        this.RaisePropertyChanged(nameof(IsBrokerDashboardPageSelected));
        this.RaisePropertyChanged(nameof(IsTrafficProfilerPageSelected));
        this.RaisePropertyChanged(nameof(IsPacketInspectorPageSelected));
        this.RaisePropertyChanged(nameof(IsScriptsPageSelected));
        this.RaisePropertyChanged(nameof(IsLogPageSelected));
        this.RaisePropertyChanged(nameof(IsSettingsPageSelected));
        this.RaisePropertyChanged(nameof(IsInfoPageSelected));
    }

    void OnSidebarExpandedChanged(object? sender, EventArgs e)
    {
        this.RaisePropertyChanged(nameof(IsSidebarExpanded));
    }

    void OnConnectionPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConnectionPageViewModel.ActiveConnectionName)
            or nameof(ConnectionPageViewModel.IsConnected)
            or null)
        {
            this.RaisePropertyChanged(nameof(WindowTitle));
        }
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

    public void ShowOverlay(object content) => _overlayQueue.Show(content);

    public void CloseOverlay(object content) => _overlayQueue.Close(content);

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
