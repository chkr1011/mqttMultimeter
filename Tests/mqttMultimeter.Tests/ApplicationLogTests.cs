using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using Xunit;

namespace mqttMultimeter.Tests;

public sealed class ApplicationLogTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("mqttMultimeter-log-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void Entries_replays_the_newest_entries_logged_before_subscribing()
    {
        using var log = new ApplicationLog(new LoggingSettings { PageEntries = 3 }, _folder);
        var logger = log.LoggerFactory.CreateLogger("Test");

        for (var number = 1; number <= 4; number++)
        {
            logger.LogInformation("Entry {Number}", number);
        }

        logger.LogError(new InvalidOperationException("Broken"), "Entry {Name}", "five");

        var entries = Read(log);

        Assert.Equal(["Entry 3", "Entry 4", "Entry five"], entries.Select(entry => entry.Message));
        Assert.Equal(LogLevel.Error, entries[^1].Level);
        Assert.Equal("Test", entries[^1].Source);
        Assert.Contains("Broken", entries[^1].Exception);
    }

    [Fact]
    public void Existing_loggers_follow_a_level_change()
    {
        var settings = new LoggingSettings { MinimumLevel = LogLevel.Warning };
        using var log = new ApplicationLog(settings, _folder);
        var logger = log.LoggerFactory.CreateLogger("Test");

        logger.LogInformation("Information at Warning");
        log.Apply(settings with { MinimumLevel = LogLevel.Debug });
        logger.LogDebug("Debug at Debug");
        log.Apply(settings with { MinimumLevel = LogLevel.Error });
        logger.LogWarning("Warning at Error");
        logger.LogError("Error at Error");

        Assert.Equal(["Debug at Debug", "Error at Error"], Read(log).Select(entry => entry.Message));
    }

    [Fact]
    public void Turning_the_file_off_and_on_keeps_the_earlier_lines_and_the_existing_loggers()
    {
        var settings = new LoggingSettings { MinimumLevel = LogLevel.Debug };
        var folder = Path.Combine(_folder, "Logs");

        using (var log = new ApplicationLog(settings, folder))
        {
            var logger = log.LoggerFactory.CreateLogger("Test");

            logger.LogDebug("Before");
            log.Apply(settings with { FileEnabled = false });
            logger.LogInformation("While off");
            log.Apply(settings);
            logger.LogInformation("After");

            Assert.Null(log.FileFailure);
        }

        // Each time the file is opened it says so.
        Assert.Collection(ReadLines(folder),
            line => Assert.EndsWith("FileDestination: The log file is open", line),
            line => Assert.EndsWith("[DBG] Test: Before", line),
            line => Assert.EndsWith("FileDestination: The log file is open", line),
            line => Assert.EndsWith("[INF] Test: After", line));
    }

    [Fact]
    public void An_unwritable_folder_is_reported_until_applying_again_succeeds()
    {
        // A file where the folder should be fails on every operating system.
        var blocker = Path.Combine(_folder, "Blocker");
        var folder = Path.Combine(blocker, "Logs");
        File.WriteAllText(blocker, string.Empty);

        var settings = new LoggingSettings();

        using (var log = new ApplicationLog(settings, folder))
        {
            var logger = log.LoggerFactory.CreateLogger("Test");

            logger.LogError("Lost");
            Assert.NotNull(log.FileFailure);
            Assert.Equal("Lost", Assert.Single(Read(log)).Message);

            File.Delete(blocker);
            log.Apply(settings);
            logger.LogError("Written");
            Assert.Null(log.FileFailure);
        }

        Assert.Collection(ReadLines(folder), line => Assert.EndsWith("The log file is open", line), line => Assert.EndsWith("Written", line));
    }

    [Fact]
    public void An_unwritable_folder_is_reported_right_after_applying_without_an_entry()
    {
        var blocker = Path.Combine(_folder, "Blocker");
        var folder = Path.Combine(blocker, "Logs");
        File.WriteAllText(blocker, string.Empty);

        var settings = new LoggingSettings { MinimumLevel = LogLevel.Error };
        using var log = new ApplicationLog(settings, folder);

        Assert.NotNull(log.FileFailure);

        File.Delete(blocker);
        log.Apply(settings);

        Assert.Null(log.FileFailure);
        Assert.Empty(Read(log));
    }

    [Fact]
    public async Task Two_instances_of_the_app_write_into_one_file_without_losing_lines()
    {
        using (var first = new ApplicationLog(new LoggingSettings(), _folder))
        using (var second = new ApplicationLog(new LoggingSettings(), _folder))
        {
            await Task.WhenAll(Task.Run(() => Write(first, "First")), Task.Run(() => Write(second, "Second")));

            Assert.Null(first.FileFailure);
            Assert.Null(second.FileFailure);
        }

        var lines = File.ReadAllLines(Assert.Single(Directory.GetFiles(_folder)));

        Assert.Equal(1_000, lines.Count(line => line.Contains("Test: First ")));
        Assert.Equal(1_000, lines.Count(line => line.Contains("Test: Second ")));
        // Plus the line of each instance which says that it opened the file.
        Assert.Equal(2_002, lines.Length);

        static void Write(ApplicationLog log, string name)
        {
            var logger = log.LoggerFactory.CreateLogger("Test");

            for (var number = 0; number < 1_000; number++)
            {
                logger.LogInformation("{Name} {Number}", name, number);
            }
        }
    }

    [Fact]
    public void Entries_which_do_not_fit_into_the_queue_are_reported()
    {
        using var log = new ApplicationLog(new LoggingSettings(), _folder);
        var logger = log.LoggerFactory.CreateLogger("Test");

        using (BlockFile())
        {
            // The queue takes 10,000 entries.
            for (var number = 0; number < 10_100; number++)
            {
                logger.LogInformation("Entry {Number}", number);
            }
        }

        Assert.True(log.HasDroppedFileEntries);
        Assert.Null(log.FileFailure);

        var settingsPage = new LogSettingsViewModel(log, new StateService(new JsonSerializerService(), _folder));
        Assert.EndsWith("some entries are missing because the disk was too slow.", settingsPage.FileStatus);

        log.Apply(log.Settings);
        Assert.False(log.HasDroppedFileEntries);
    }

    [Fact]
    public async Task Logging_does_not_wait_while_the_file_is_closed()
    {
        var settings = new LoggingSettings();
        using var log = new ApplicationLog(settings, _folder);
        var logger = log.LoggerFactory.CreateLogger("Test");
        Task apply;

        using (BlockFile())
        {
            logger.LogInformation("Before");
            apply = Task.Run(() => log.Apply(settings with { FileEnabled = false }));
            await Task.Delay(200);

            await Task.Run(() => logger.LogInformation("While closing")).WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(apply.IsCompleted);
        }

        await apply;
        Assert.Contains(ReadLines(_folder), line => line.EndsWith("Before"));
    }

    /// <summary>
    /// Makes writing the file wait like a slow disk does, for at most ten seconds. The file sink uses this
    /// mutex to share the file between processes.
    /// </summary>
    IDisposable BlockFile()
    {
        var name = Path.Combine(_folder, "mqttMultimeter.log").Replace(Path.DirectorySeparatorChar, ':') + ".serilog";
        var blocked = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();

        // A mutex belongs to its thread.
        var thread = new Thread(() =>
        {
            using var mutex = new Mutex(false, name);
            mutex.WaitOne();
            blocked.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        thread.Start();
        blocked.Wait();

        return Disposable.Create(() =>
        {
            release.Set();
            thread.Join();
        });
    }

    static List<ApplicationLogEntry> Read(ApplicationLog log)
    {
        var entries = new List<ApplicationLogEntry>();
        using var subscription = log.Entries.Subscribe(entries.Add);

        return entries;
    }

    static string[] ReadLines(string folder)
    {
        return Directory.Exists(folder) ? Directory.GetFiles(folder).Order().SelectMany(File.ReadAllLines).ToArray() : [];
    }
}
