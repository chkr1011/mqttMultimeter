using mqttMultimeter.Common;
using mqttMultimeter.Services.Updates.Model;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace mqttMultimeter.Controls;

public sealed class UpdateAvailableViewModel : BaseViewModel
{
    readonly Action _openDownloadPage;

    public UpdateAvailableViewModel()
        : this(
            "1.10.0.318",
            "2026.12.0",
            [
                new UpdateReleaseInfo(
                    new Version(2026, 12, 0),
                    "2026.12.0",
                    new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                    "## What's Changed\n* Add Light/Dark theme support\n* Improve UI performance",
                    null)
            ],
            static () => { })
    {
    }

    public UpdateAvailableViewModel(
        string currentVersion,
        string latestVersion,
        IReadOnlyList<UpdateReleaseInfo> releases,
        Action openDownloadPage)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        ArgumentNullException.ThrowIfNull(latestVersion);
        ArgumentNullException.ThrowIfNull(releases);
        _openDownloadPage = openDownloadPage ?? throw new ArgumentNullException(nameof(openDownloadPage));

        CurrentVersion = FormatVersion(currentVersion);
        LatestVersion = FormatVersion(latestVersion);
        Releases = releases.Select(release => new UpdateReleaseViewModel(release)).ToList();

        SummaryText = Releases.Count == 1
            ? "1 new release is available."
            : $"{Releases.Count} new releases are available.";

        CancelCommand = ReactiveCommand.Create(Cancel);
        DownloadCommand = ReactiveCommand.Create(Download);
    }

    public event EventHandler? CloseRequested;

    public string CurrentVersion { get; }

    public string LatestVersion { get; }

    public string SummaryText { get; }

    public IReadOnlyList<UpdateReleaseViewModel> Releases { get; }

    public ReactiveCommand<RxVoid, RxVoid> CancelCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> DownloadCommand { get; }

    void Cancel()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    void Download()
    {
        _openDownloadPage();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    static string FormatVersion(string version)
    {
        var trimmed = version.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? trimmed
            : $"v{trimmed}";
    }
}
