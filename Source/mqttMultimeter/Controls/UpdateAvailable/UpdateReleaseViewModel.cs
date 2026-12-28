using System.Globalization;
using mqttMultimeter.Services.Updates.Model;
using mqttMultimeter.Text;

namespace mqttMultimeter.Controls;

public sealed class UpdateReleaseViewModel
{
    public UpdateReleaseViewModel(UpdateReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);

        VersionDisplay = VersionDisplayFormatter.FormatWithPrefix(release.VersionDisplay);
        PublishedDateDisplay = release.PublishedAt?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        Changelog = release.Changelog;
    }

    public UpdateReleaseViewModel(string versionDisplay, string publishedDateDisplay, string changelog)
    {
        VersionDisplay = versionDisplay;
        PublishedDateDisplay = publishedDateDisplay;
        Changelog = changelog;
    }

    public string VersionDisplay { get; }

    public string PublishedDateDisplay { get; }

    public bool HasPublishedDate => !string.IsNullOrEmpty(PublishedDateDisplay);

    public string Changelog { get; }
}
