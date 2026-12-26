using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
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
            .With(new X11PlatformOptions
            {
                WmClass = "io.github.chkr1011.mqttMultimeter"
            })
            .WithInterFont()
            .With(new FontManagerOptions
            {
                FontFallbacks = CreateFontFallbacks()
            });

        if (Debugger.IsAttached)
        {
            appBuilder = appBuilder.LogToTrace();
        }

        return appBuilder;
    }

    static FontFallback[] CreateFontFallbacks()
    {
        if (OperatingSystem.IsWindows())
        {
            return
            [
                new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                new FontFallback { FontFamily = new FontFamily("SimSun") },
                new FontFallback { FontFamily = new FontFamily("Yu Gothic UI") },
                new FontFallback { FontFamily = new FontFamily("Malgun Gothic") }
            ];
        }

        if (OperatingSystem.IsMacOS())
        {
            return
            [
                new FontFallback { FontFamily = new FontFamily("PingFang SC") },
                new FontFallback { FontFamily = new FontFamily("PingFang TC") },
                new FontFallback { FontFamily = new FontFamily("Hiragino Sans") },
                new FontFallback { FontFamily = new FontFamily("Apple SD Gothic Neo") }
            ];
        }

        return
        [
            new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
            new FontFallback { FontFamily = new FontFamily("Noto Sans CJK TC") },
            new FontFallback { FontFamily = new FontFamily("Noto Sans CJK JP") },
            new FontFallback { FontFamily = new FontFamily("Noto Sans CJK KR") },
            new FontFallback { FontFamily = new FontFamily("WenQuanYi Micro Hei") },
            new FontFallback { FontFamily = new FontFamily("WenQuanYi Zen Hei") },
            new FontFallback { FontFamily = new FontFamily("Droid Sans Fallback") }
        ];
    }
}