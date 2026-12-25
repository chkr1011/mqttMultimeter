using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;
using mqttMultimeter.Services.Updates.Model;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class UpdateAvailableViewModelTests
{
    [TestMethod]
    public void Constructor_FormatsVersionsSummaryAndReleases()
    {
        var releases = new[]
        {
            new UpdateReleaseInfo(
                new Version(2026, 12, 0),
                "2026.12.0",
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                "* Second change",
                "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.12.0"),
            new UpdateReleaseInfo(
                new Version(2026, 11, 0),
                "2026.11.0",
                null,
                "* First change",
                "https://github.com/chkr1011/mqttMultimeter/releases/tag/v2026.11.0")
        };

        var viewModel = new UpdateAvailableViewModel("1.10.0.318", "v2026.12.0", releases, static () => { });

        Assert.AreEqual("v1.10.0.318", viewModel.CurrentVersion);
        Assert.AreEqual("v2026.12.0", viewModel.LatestVersion);
        Assert.AreEqual("2 new releases are available.", viewModel.SummaryText);
        Assert.HasCount(2, viewModel.Releases);
        Assert.AreEqual("v2026.12.0", viewModel.Releases[0].VersionDisplay);
        Assert.IsTrue(viewModel.Releases[0].HasPublishedDate);
        Assert.AreEqual("* Second change", viewModel.Releases[0].Changelog);
        Assert.IsFalse(viewModel.Releases[1].HasPublishedDate);
    }

    [TestMethod]
    public void CancelCommand_ClosesWithoutOpeningDownloadPage()
    {
        var downloadCalls = 0;
        var closeCalls = 0;

        var viewModel = new UpdateAvailableViewModel(
            "1.10.0.318",
            "2026.12.0",
            [new UpdateReleaseInfo(new Version(2026, 12, 0), "2026.12.0", null, "Changes", null)],
            () => downloadCalls++);

        viewModel.CloseRequested += (_, _) => closeCalls++;

        viewModel.CancelCommand.Execute().Subscribe();

        Assert.AreEqual(0, downloadCalls);
        Assert.AreEqual(1, closeCalls);
    }

    [TestMethod]
    public void DownloadCommand_OpensDownloadPageAndCloses()
    {
        var downloadCalls = 0;
        var closeCalls = 0;

        var viewModel = new UpdateAvailableViewModel(
            "1.10.0.318",
            "2026.12.0",
            [new UpdateReleaseInfo(new Version(2026, 12, 0), "2026.12.0", null, "Changes", null)],
            () => downloadCalls++);

        viewModel.CloseRequested += (_, _) => closeCalls++;

        viewModel.DownloadCommand.Execute().Subscribe();

        Assert.AreEqual(1, downloadCalls);
        Assert.AreEqual(1, closeCalls);
    }
}
