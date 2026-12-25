using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Info;

public sealed partial class InfoPageView : UserControl
{
    public InfoPageView()
    {
        InitializeComponent();
        Licenses.Markdown = ReadEmbeddedMarkdown();
    }

    static void Launch(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = true
        });
    }

    void OnLatestVersionClicked(object? sender, PointerPressedEventArgs e)
    {
        ((InfoPageViewModel)DataContext!).HandleLatestVersionClicked();
    }

    void OnOpenHomepage(object? sender, RoutedEventArgs e)
    {
        Launch("https://github.com/chkr1011/mqttMultimeter");
    }

    void OnReportBug(object? sender, RoutedEventArgs e)
    {
        Launch("https://github.com/chkr1011/mqttMultimeter/issues/new");
    }

    void OnRequestFeature(object? sender, RoutedEventArgs e)
    {
        Launch("https://github.com/chkr1011/mqttMultimeter/issues/new");
    }

    void OpenUrlFromButtonTag(object? sender, RoutedEventArgs e)
    {
        Launch((sender as Button)?.Tag as string ?? string.Empty);
    }

    static string ReadEmbeddedMarkdown()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("mqttMultimeter.THIRD-PARTY-NOTICES.md");

        if (stream == null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
