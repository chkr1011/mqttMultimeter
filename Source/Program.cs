using System.Diagnostics;
using Avalonia;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using ReactiveUI.Avalonia;

namespace mqttMultimeter;

static class Program
{
    public static void Main(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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