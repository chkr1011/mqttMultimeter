using System;
using System.IO;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using Xunit;

namespace mqttMultimeter.Tests;

public sealed class LogSettingsViewModelTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("mqttMultimeter-settings-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task Apply_changes_the_log_and_saves_the_settings_at_once()
    {
        var settings = new LoggingSettings { MinimumLevel = LogLevel.Warning, FileEnabled = false, RetainedFiles = 2, PageEntries = 42 };
        using var log = new ApplicationLog(settings, Path.Combine(_folder, "Logs"));
        var logger = log.LoggerFactory.CreateLogger("Test");
        var section = Create(log);

        Assert.Equal(LogLevel.Warning, section.SelectedLevel);
        Assert.False(section.IsFileEnabled);

        section.SelectedLevel = LogLevel.Debug;
        section.IsFileEnabled = true;

        // Nothing changes before Apply.
        Assert.False(logger.IsEnabled(LogLevel.Debug));

        await section.ApplyCommand.Execute();

        Assert.True(logger.IsEnabled(LogLevel.Debug));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_folder, "Logs")));

        // A new start reads what was saved, with the values which are only in the file.
        var saved = new StateService(new JsonSerializerService(), _folder).Get<LoggingSettings>(LoggingSettings.StateKey);
        Assert.Equal(settings with { MinimumLevel = LogLevel.Debug, FileEnabled = true }, saved);
        Assert.Contains("\"Debug\"", await File.ReadAllTextAsync(Path.Combine(_folder, "Logging.json")));
    }

    [Fact]
    public async Task The_status_says_where_the_file_is_or_why_there_is_none()
    {
        var blocker = Path.Combine(_folder, "Blocker");
        var folder = Path.Combine(blocker, "Logs");
        await File.WriteAllTextAsync(blocker, string.Empty);

        using var log = new ApplicationLog(new LoggingSettings { FileEnabled = false }, folder);
        var section = Create(log);
        Assert.Equal("The log file is off.", section.FileStatus);

        section.IsFileEnabled = true;
        await section.ApplyCommand.Execute();
        Assert.StartsWith("The log file cannot be written: ", section.FileStatus);

        File.Delete(blocker);
        await section.ApplyCommand.Execute();
        Assert.Equal($"The log is written to {folder}", section.FileStatus);
    }

    [Fact]
    public void A_level_which_is_only_set_in_the_file_is_offered_as_well()
    {
        using var log = new ApplicationLog(new LoggingSettings { MinimumLevel = LogLevel.Critical, FileEnabled = false }, _folder);

        var section = Create(log);

        Assert.Equal([LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical], section.Levels);
        Assert.Equal(LogLevel.Critical, section.SelectedLevel);
    }

    LogSettingsViewModel Create(ApplicationLog log)
    {
        return new LogSettingsViewModel(log, new StateService(new JsonSerializerService(), _folder));
    }
}
