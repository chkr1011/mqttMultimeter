using System;
using System.IO;
using System.Threading.Tasks;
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
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.State;
using mqttMultimeter.Services.Updates;
using ReactiveUI;
using ViewLocator = mqttMultimeter.Common.ViewLocator;

namespace mqttMultimeter;

public sealed class App : Application, IAsyncDisposable
{
    static ILogger<App>? _logger;
    static MainViewModel? _mainViewModel;

    readonly ApplicationLog _applicationLog;
    readonly ServiceProvider _serviceProvider;
    readonly StateService _stateService;
    
    readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Null until the app is created.
    /// </summary>
    internal static ILogger? Logger => _logger;

    public App()
    {
        // Created by hand because the log settings are read before the container exists.
        var jsonSerializerService = new JsonSerializerService();
        _stateService = new StateService(jsonSerializerService);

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
        
        _serviceProvider = new ServiceCollection()
            // Services
            .AddSingleton(provider => new DropReporter(provider.GetRequiredService<ILogger<DropReporter>>(),
                TimeSpan.FromMilliseconds(_applicationLog.Settings.DropSummaryMs)))
            .AddSingleton<MqttClientService>()
            .AddSingleton<AppUpdateService>()
            .AddSingleton(jsonSerializerService)
            .AddSingleton(_stateService)
            .AddSingleton<InflightPageItemExportService>()
            // Pages
            .AddSingleton<ConnectionPageViewModel>()
            .AddSingleton<PublishPageViewModel>()
            .AddSingleton<SubscriptionsPageViewModel>()
            .AddSingleton<PacketInspectorPageViewModel>()
            .AddSingleton<TopicExplorerPageViewModel>()
            .AddSingleton<InflightPageViewModel>()
            .AddSingleton<LogPageViewModel>()
            .AddSingleton<SettingsSectionViewModel, LogSettingsViewModel>()
            .AddSingleton<SettingsPageViewModel>()
            .AddSingleton<InfoPageViewModel>()
            .AddSingleton<MainViewModel>()
            .AddTransient(typeof(ILogger<>), typeof(Logger<>))
            // The container only disposes what it creates itself, which includes the result of a factory.
            .AddSingleton<ILoggerFactory>(_ => _loggerFactory)
            .AddSingleton(_ => _applicationLog)
            .BuildServiceProvider();

        // Services are disposed in the reverse order of creation. Creating the log first keeps it open until the end.
        _serviceProvider.GetRequiredService<ApplicationLog>();

        var versions = AppVersions.Current;
        _logger.LogInformation("Starting mqttMultimeter {AppVersion} on {OperatingSystem} with .NET {DotNetVersion}, Avalonia {AvaloniaVersion} and MQTTnet {MqttNetVersion}",
            versions.App,
            versions.OperatingSystem,
            versions.DotNet,
            versions.Avalonia,
            versions.MqttNet);

        var viewLocator = new ViewLocator();
        DataTemplates.Add(viewLocator);

        _serviceProvider.GetRequiredService<AppUpdateService>().EnableUpdateChecks();
        _mainViewModel = _serviceProvider.GetService<MainViewModel>();
        
       
    }

    
    /// <summary>
    /// Disposes every service that the container has created.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        return _serviceProvider.DisposeAsync();
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Current!.RequestedThemeVariant = ThemeVariant.Dark;
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };

            mainWindow.Closing += (_, __) =>
            {
                _stateService.Write().GetAwaiter().GetResult();
            };

            desktop.MainWindow = mainWindow;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView
            {
                DataContext = _mainViewModel
            };
        }

        if (_stateService.DamagedFiles.Count > 0)
        {
            var message = $"Some saved data could not be read, so the app starts without it. The damaged files were kept:\n{string.Join('\n', _stateService.DamagedFiles)}";
            if (_stateService.HasDataNotToSave)
            {
                message += "\nA file without the ending \".damaged\" could not be renamed. Changes to its data are not saved until you repair or remove it.";
            }

            ShowException(new InvalidDataException(message));
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void ShowException(Exception exception)
    {
        _logger!.LogError(exception, "An error is shown to the user: {ErrorMessage}", exception.Message);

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
            // Consider using a Stack so that multiple contents like windows etc. can be stacked.
            _mainViewModel!.OverlayContent = null;
        };

        _mainViewModel!.OverlayContent = errorBox;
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