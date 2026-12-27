using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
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
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Theme;
using mqttMultimeter.Services.Updates;
using ReactiveUI;
using ViewLocator = mqttMultimeter.Common.ViewLocator;

namespace mqttMultimeter;

public sealed class App : Application, IAsyncDisposable
{
    static readonly TimeSpan MinimumSplashDuration = TimeSpan.FromSeconds(1);

    static ILogger<App>? _logger;
    static MainViewModel? _mainViewModel;

    readonly ApplicationLog _applicationLog;
    readonly JsonSerializerService _jsonSerializerService = new();
    readonly ILoggerFactory _loggerFactory;
    readonly StateService _stateService;

    ServiceProvider? _serviceProvider;
    ThemeService? _themeService;

    /// <summary>
    /// Null until the app is created.
    /// </summary>
    internal static ILogger? Logger => _logger;

    public App()
    {
        // Created by hand because the log settings are read before the container exists.
        _stateService = new StateService(_jsonSerializerService);

        LoggingSettings? loggingSettings = null;
        Exception? loggingSettingsFailure = null;
        try
        {
            loggingSettings = _stateService.Get<LoggingSettings>(LoggingSettings.StateKey);
        }
        catch (Exception exception)
        {
            loggingSettingsFailure = exception;
        }

        _applicationLog = new ApplicationLog(loggingSettings ?? new LoggingSettings(), StateService.GetFolder("Logs"));
        _loggerFactory = _applicationLog.LoggerFactory;

        _logger = _loggerFactory.CreateLogger<App>();
        if (loggingSettingsFailure != null)
        {
            _logger.LogWarning(loggingSettingsFailure, "Reading the saved state failed, the default log settings are used");
        }

        AppDomain.CurrentDomain.UnhandledException += OnCrash;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        #if DEBUG
        this.AttachDeveloperTools(o =>
        {
            o.AddMicrosoftLoggerObservable(_loggerFactory);
        });
        #endif

        var versions = AppVersions.Current;
        _logger.LogInformation("Starting mqttMultimeter {AppVersion} on {OperatingSystem} with .NET {DotNetVersion}, Avalonia {AvaloniaVersion} and MQTTnet {MqttNetVersion}",
            versions.App,
            versions.OperatingSystem,
            versions.DotNet,
            versions.Avalonia,
            versions.MqttNet);

        var viewLocator = new ViewLocator();
        DataTemplates.Add(viewLocator);
    }

    /// <summary>
    /// Disposes every service that the container has created. Called once the UI loop has ended,
    /// however the app was closed.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_serviceProvider is not null)
        {
            await _serviceProvider.DisposeAsync().ConfigureAwait(false);
        }

        // Last, so that the services can log until their end.
        _applicationLog.Dispose();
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
        _logger!.LogError(exception, "An error is shown to the user: {ErrorMessage}", exception.Message);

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
            .AddSingleton(provider => new DropReporter(provider.GetRequiredService<ILogger<DropReporter>>(),
                TimeSpan.FromMilliseconds(_applicationLog.Settings.DropSummaryMs)))
            .AddSingleton<IScriptSessionStore, ScriptSessionStore>()
            .AddSingleton<IScriptEngineService, JavaScriptEngineService>()
            .AddSingleton<IScriptHookService, ScriptHookService>()
            .AddSingleton<IMqttClientService, MqttClientService>()
            .AddSingleton<IScriptClientAdapter, ScriptClientAdapter>()
            .AddSingleton<ScriptAutoResponderService>()
            .AddSingleton<AppUpdateService>()
            .AddSingleton(_jsonSerializerService)
            .AddSingleton<IStateService>(_stateService)
            .AddSingleton<ISecretStore, OsSecretStore>()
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
            .AddSingleton<BrokerDashboardPageViewModel>()
            .AddSingleton<InflightPageViewModel>()
            .AddSingleton<LogPageViewModel>()
            .AddSingleton<LogSettingsViewModel>()
            .AddSingleton<SettingsPageViewModel>()
            .AddSingleton<InfoPageViewModel>()
            .AddSingleton<MainViewModel>()
            .AddTransient(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(_loggerFactory)
            .AddSingleton(_applicationLog)
            .BuildServiceProvider();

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
                return;
            }

            var mainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };

            mainWindow.Closing += (_, __) =>
            {
                _stateService.Write().GetAwaiter().GetResult();
            };

            desktop.MainWindow = mainWindow;

            mainWindow.Show();
            markClosingByApp();
            splashWindow.Close();

            ShowDamagedFilesWarningIfNeeded();
        }
        catch (OperationCanceledException)
        {
            // The splash window was closed, so the app is closing.
        }
        catch (Exception exception)
        {
            _logger!.LogError(exception, "Failed to initialize application");
            markClosingByApp();
            splashWindow.Close();
        }
    }

    void ShowDamagedFilesWarningIfNeeded()
    {
        if (_stateService.DamagedFiles.Count == 0)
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
    
    
    void OnCrash(object sender, UnhandledExceptionEventArgs e)
    {
        _logger!.LogCritical(e.ExceptionObject as Exception, "The app crashed");

        // The process ends now and nothing else will close the log.
        _applicationLog.Dispose();
    }

    void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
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
        _logger!.LogError(e.Exception, "Unobserved task exception");
        e.SetObserved();
    }

}