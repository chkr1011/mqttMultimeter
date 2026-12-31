using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Controls;
using mqttMultimeter.Controls.PayloadDiff;
using mqttMultimeter.Logging;
using mqttMultimeter.Main;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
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
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.Sidebar;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using ReactiveUI;
using ViewLocator = mqttMultimeter.Common.ViewLocator;

namespace mqttMultimeter;

public sealed class App : Application
{
    static readonly TimeSpan MinimumSplashDuration = TimeSpan.FromSeconds(1);

    static MainViewModel? _mainViewModel;

    ServiceProvider? _serviceProvider;
    IStateService? _stateService;
    ThemeService? _themeService;
    
    internal static readonly ILoggerFactory SharedLoggerFactory = LoggerFactory.Create(builder =>
    {
#if DEBUG
        builder.SetMinimumLevel(LogLevel.Debug);
        builder.AddDebug();
#endif
    });

    readonly ILoggerFactory _loggerFactory;
    readonly ILogger<App> _logger;

    public App()
    {
        _loggerFactory = SharedLoggerFactory;
        _logger = _loggerFactory.CreateLogger<App>();
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        #if DEBUG
        this.AttachDeveloperTools(o =>
        {
            o.AddMicrosoftLoggerObservable(_loggerFactory);
        });
        #endif

        var viewLocator = new ViewLocator();
        DataTemplates.Add(viewLocator);
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            RequestedThemeVariant = ThemeVariant.Dark;

            var splashWindow = new SplashWindow(AppUpdateService.GetCurrentVersionDisplay());
            var startupStopwatch = Stopwatch.StartNew();
            var splashClosedCts = new CancellationTokenSource();
            var isClosingSplashFromStartup = false;

            splashWindow.Closed += (_, _) =>
            {
                if (!isClosingSplashFromStartup)
                {
                    splashClosedCts.Cancel();
                }

                splashClosedCts.Dispose();
            };

            splashWindow.Opened += (_, _) =>
            {
                Dispatcher.UIThread.Post(
                    () => _ = CompleteDesktopStartupAsync(
                        desktop,
                        splashWindow,
                        startupStopwatch,
                        () => isClosingSplashFromStartup = true,
                        splashClosedCts.Token),
                    DispatcherPriority.Background);
            };

            desktop.MainWindow = splashWindow;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            InitializeServices();
            _themeService!.ApplyTheme();

            singleViewPlatform.MainView = new MainView
            {
                DataContext = _mainViewModel
            };

            ShowDamagedFilesWarningIfNeeded();
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void ShowException(Exception exception)
    {
        if (_mainViewModel is null)
        {
            return;
        }

        var viewModel = new ErrorBoxViewModel
        {
            Message = exception.Message,
            Exception = exception.ToString()
        };

        var errorBox = new ErrorBox
        {
            DataContext = viewModel
        };

        errorBox.Closed += (_, __) =>
        {
            _mainViewModel.CloseOverlay(errorBox);
        };

        _mainViewModel.ShowOverlay(errorBox);
    }

    void InitializeServices()
    {
        if (_serviceProvider is not null)
        {
            return;
        }

        _serviceProvider = new ServiceCollection()
            // Services
            .AddSingleton<IScriptSessionStore, ScriptSessionStore>()
            .AddSingleton<IScriptEngineService, JavaScriptEngineService>()
            .AddSingleton<IScriptHookService, ScriptHookService>()
            .AddSingleton<IOAuth2TokenService, OAuth2TokenService>()
            .AddSingleton<ITlsBrokerInspectorService, TlsBrokerInspectorService>()
            .AddSingleton<IMqttClientService, MqttClientService>()
            .AddSingleton<IScriptClientAdapter, ScriptClientAdapter>()
            .AddSingleton<ScriptAutoResponderService>()
            .AddSingleton<AppUpdateService>()
            .AddSingleton<JsonSerializerService>()
            .AddSingleton<IStateService, StateService>()
            .AddSingleton<ISecretStore, OsSecretStore>()
            .AddSingleton<SidebarService>()
            .AddSingleton<ThemeService>()
            .AddSingleton<ConnectionExportService>()
            .AddSingleton<InflightPageItemExportService>()
            // Pages
            .AddSingleton<ConnectionPageViewModel>()
            .AddSingleton<PublishPageViewModel>()
            .AddSingleton<SubscriptionsPageViewModel>()
            .AddSingleton<ScriptsPageViewModel>()
            .AddSingleton<PacketInspectorPageViewModel>()
            .AddSingleton<TopicExplorerPageViewModel>()
            .AddSingleton<PayloadChartsPageViewModel>(sp => new PayloadChartsPageViewModel(
                sp.GetRequiredService<IMqttClientService>(),
                sp.GetRequiredService<ILogger<PayloadChartsPageViewModel>>(),
                sp.GetRequiredService<IStateService>(),
                () =>
                {
                    var connPage = sp.GetRequiredService<ConnectionPageViewModel>();
                    return connPage.ActiveConnectionName ?? connPage.Items.SelectedItem?.Name;
                }))
            .AddSingleton<BrokerDashboardPageViewModel>()
            .AddSingleton<TrafficProfilerPageViewModel>()
            .AddSingleton<InflightPageViewModel>()
            .AddSingleton<LogPageViewModel>()
            .AddSingleton<SettingsPageViewModel>()
            .AddSingleton<InfoPageViewModel>()
            .AddSingleton<MainViewModel>()
            .AddTransient(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(_loggerFactory)
            .BuildServiceProvider();

        _stateService = _serviceProvider.GetRequiredService<IStateService>();
        PayloadDiffPreferences.Initialize(_stateService);
        _themeService = _serviceProvider.GetRequiredService<ThemeService>();
        _ = _serviceProvider.GetRequiredService<ScriptAutoResponderService>();
        _mainViewModel = _serviceProvider.GetRequiredService<MainViewModel>();
        _serviceProvider.GetRequiredService<AppUpdateService>().StartUpdateCheck();
    }

    async Task CompleteDesktopStartupAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        SplashWindow splashWindow,
        Stopwatch startupStopwatch,
        Action markClosingByApp,
        CancellationToken cancellationToken)
    {
        try
        {
            InitializeServices();
            _themeService!.ApplyTheme();

            var remainingDelay = SplashWindow.CalculateRemainingDelay(startupStopwatch.Elapsed, MinimumSplashDuration);
            if (remainingDelay > TimeSpan.Zero)
            {
                await Task.Delay(remainingDelay, cancellationToken);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _serviceProvider?.Dispose();
                return;
            }

            var mainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };

            mainWindow.Closing += (_, __) =>
            {
                _stateService?.Write().GetAwaiter().GetResult();
            };

            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => _serviceProvider?.Dispose();

            mainWindow.Show();
            markClosingByApp();
            splashWindow.Close();
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            ShowDamagedFilesWarningIfNeeded();
        }
        catch (OperationCanceledException)
        {
            _serviceProvider?.Dispose();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to initialize application");
            _serviceProvider?.Dispose();
            markClosingByApp();
            splashWindow.Close();
        }
    }

    void ShowDamagedFilesWarningIfNeeded()
    {
        if (_stateService is null || _stateService.DamagedFiles.Count == 0)
        {
            return;
        }

        var message = $"Some saved data could not be read, so the app starts without it. The damaged files were kept:\n{string.Join('\n', _stateService.DamagedFiles)}";
        if (_stateService.HasDataNotToSave)
        {
            message += "\nA file without the ending \".damaged\" could not be renamed. Changes to its data are not saved until you repair or remove it.";
        }

        ShowException(new InvalidDataException(message));
    }
    
    
    void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "Unhandled exception");
        ShowException(e.Exception);
        e.Handled = true;
    }

    void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        // Log only. An unobserved task exception belongs to work nobody is waiting on
        // anymore, so the app is still healthy and there is nothing for the user to act
        // on. Third party libraries raise these routinely - Avalonia's X11 backend for
        // example fails to reach com.canonical.AppMenu.Registrar on desktops without a
        // global menu - and an error overlay for each one would just interrupt the user.
        _logger.LogError(e.Exception, "Unobserved task exception");
        e.SetObserved();
    }

}