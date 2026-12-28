using System.Reflection;
using Avalonia;
using Avalonia.Controls;

namespace mqttMultimeter.Pages.Info;

public sealed partial class InfoLicensesSectionView : UserControl
{
    bool _isLoaded;

    public InfoLicensesSectionView()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (!_isLoaded && change.Property == IsVisibleProperty && IsVisible)
        {
            _isLoaded = true;
            Licenses.Markdown = ReadEmbeddedMarkdown();
        }
    }

    static string ReadEmbeddedMarkdown()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("mqttMultimeter.THIRD-PARTY-NOTICES.md");
        if (stream is null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
