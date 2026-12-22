using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using ReactiveUI.Avalonia;

namespace mqttMultimeter;

static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var appBuilder = BuildAvaloniaApp();
        var exitCode = appBuilder.StartWithClassicDesktopLifetime(args);

        // The windows are closed and the UI loop has ended. Nothing would run a continuation
        // on the UI thread anymore, so do not capture its context.
        if (appBuilder.Instance is App app)
        {
            await app.DisposeAsync().ConfigureAwait(false);
        }

        return exitCode;
    }

    // Do not remove this method! It is required for the Designer.
    static AppBuilder BuildAvaloniaApp()
    {
        var appBuilder = AppBuilder.Configure<App>()
            .UseReactiveUI(rxui => rxui.WithExceptionHandler(new LogObserverExceptionHandler(App.SharedLoggerFactory.CreateLogger<App>())))
            .UsePlatformDetect()
            .WithInterFont();

        if (Debugger.IsAttached)
        {
            appBuilder = appBuilder.LogToTrace();
        }

        return appBuilder;
    }
}