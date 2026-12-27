using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MQTTnet.Formatter;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Logging;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Log;

[TestClass]
public sealed class ApplicationLogPageTests : IDisposable
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    readonly string _folder = Directory.CreateTempSubdirectory("mqttMultimeter-page-").FullName;
    readonly DropReporter _dropReporter = new(NullLogger<DropReporter>.Instance, TimeSpan.FromHours(1));
    readonly MqttClientService _mqttClientService;

    public ApplicationLogPageTests()
    {
        _mqttClientService = new MqttClientService(NullLogger<MqttClientService>.Instance, _dropReporter);
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public async Task Application_entries_are_shown_without_recording()
    {
        using var log = CreateLog();
        var logger = log.LoggerFactory.CreateLogger("Test");

        logger.LogInformation("Before the page");
        var page = new LogPageViewModel(_mqttClientService, log);
        logger.LogWarning("After the page");

        await Until(() => page.Items.Count == 2);

        Assert.IsFalse(page.IsRecordingEnabled);
        CollectionAssert.AreEqual(new[] { "Before the page", "After the page" }, page.Items.Select(item => item.Message).ToArray());
        CollectionAssert.AreEqual(new[] { "Information", "Warning" }, page.Items.Select(item => item.Level).ToArray());
        CollectionAssert.AreEqual(new[] { false, true }, page.Items.Select(item => item.IsWarning).ToArray());
    }

    [TestMethod]
    public async Task The_application_list_has_its_own_cap()
    {
        using var log = CreateLog(pageEntries: 3);
        var logger = log.LoggerFactory.CreateLogger("Test");
        var page = new LogPageViewModel(_mqttClientService, log);

        for (var number = 1; number <= 10; number++)
        {
            logger.LogInformation("Entry {Number}", number);
        }

        await Until(() => page.Items.LastOrDefault()?.Message == "Entry 10");

        CollectionAssert.AreEqual(new[] { "Entry 8", "Entry 9", "Entry 10" }, page.Items.Select(item => item.Message).ToArray());
    }

    [TestMethod]
    public async Task Client_entries_have_their_own_list_with_local_time()
    {
        using var log = CreateLog();
        var page = new LogPageViewModel(_mqttClientService, log);
        page.StartStopRecording();

        var before = DateTimeOffset.Now;
        await RecordClientEntries(page);
        var after = DateTimeOffset.Now;

        Assert.IsTrue(page.IsClientLogShown);
        foreach (var item in page.Items)
        {
            Assert.IsInRange(before, after, item.Timestamp);
            Assert.AreEqual(TimeZoneInfo.Local.GetUtcOffset(item.Timestamp), item.Timestamp.Offset);
        }

        page.SelectedSource = page.Sources[0];
        Assert.IsEmpty(page.Items);
    }

    [TestMethod]
    public async Task The_number_of_entries_follows_the_shown_list()
    {
        using var log = CreateLog();
        var page = new LogPageViewModel(_mqttClientService, log);
        var changes = new List<string?>();
        page.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        log.LoggerFactory.CreateLogger("Test").LogInformation("Application entry");
        await Until(() => page.ItemCount == 1);

        Assert.IsTrue(page.HasItems);
        Assert.Contains(nameof(page.ItemCount), changes);
        Assert.Contains(nameof(page.HasItems), changes);

        changes.Clear();
        page.SelectedSource = page.Sources.Single(source => source.Value == LogSource.MqttClient);

        Assert.AreEqual(0, page.ItemCount);
        Assert.IsFalse(page.HasItems);
        Assert.Contains(nameof(page.ItemCount), changes);
        Assert.Contains(nameof(page.HasItems), changes);
    }

    [TestMethod]
    public async Task Clear_removes_the_shown_list_only()
    {
        using var log = CreateLog();
        var page = new LogPageViewModel(_mqttClientService, log);
        page.StartStopRecording();
        log.LoggerFactory.CreateLogger("Test").LogInformation("Application entry");
        await Until(() => page.Items.Count == 1);

        await RecordClientEntries(page);
        page.ClearItems();
        await Until(() => page.Items.Count == 0);

        page.SelectedSource = page.Sources[0];
        Assert.AreEqual("Application entry", Assert.ContainsSingle(page.Items).Message);
    }

    [TestMethod]
    public async Task Export_writes_the_application_entries_and_the_client_entries_on_request()
    {
        using var log = CreateLog();
        var page = new LogPageViewModel(_mqttClientService, log);
        page.StartStopRecording();
        log.LoggerFactory.CreateLogger("Test").LogInformation("Application entry");
        await Until(() => page.Items.Count == 1);
        await RecordClientEntries(page);

        var path = Path.Combine(_folder, "report.txt");

        // The application entries are exported whatever list is shown.
        await page.Export(path);
        var report = await File.ReadAllTextAsync(path);

        Assert.Contains("Test: Application entry", report);
        Assert.DoesNotContain("MqttClient", report);

        page.IsClientLogExported = true;
        await page.Export(path);
        report = await File.ReadAllTextAsync(path);

        Assert.Contains("Test: Application entry", report);
        Assert.Contains("MqttClient: Disconnecting", report);
    }

    ApplicationLog CreateLog(int pageEntries = 100)
    {
        return new ApplicationLog(new LoggingSettings { FileEnabled = false, PageBufferMs = 50, PageEntries = pageEntries }, _folder);
    }

    /// <summary>
    /// Selects the client list and fills it with what MQTTnet logs when a connection is lost.
    /// </summary>
    async Task RecordClientEntries(LogPageViewModel page)
    {
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (item, broker) = FakeBroker.Start(MqttProtocolVersion.V311, _ => close.Task);

        await _mqttClientService.Connect(item).WaitAsync(Timeout);
        close.SetResult();
        await broker.WaitAsync(Timeout);

        page.SelectedSource = page.Sources.Single(source => source.Value == LogSource.MqttClient);
        await Until(() => page.Items.Count > 0);

        // Let the batches which are still on their way arrive.
        await Task.Delay(TimeSpan.FromSeconds(1));
    }

    static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            Assert.IsTrue(DateTime.UtcNow < deadline, "The page did not get the entries.");
            await Task.Delay(10);
        }
    }
}
