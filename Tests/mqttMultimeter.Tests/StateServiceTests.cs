using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using Xunit;

namespace mqttMultimeter.Tests;

public sealed class StateServiceTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("mqttMultimeter-state-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void Get_reads_the_stored_data()
    {
        WriteLoggingState("""{ "MinimumLevel": "Warning" }""");

        var settings = Create().Get<LoggingSettings>(LoggingSettings.StateKey);

        Assert.Equal(new LoggingSettings { MinimumLevel = LogLevel.Warning }, settings);
    }

    [Fact]
    public void Get_returns_null_for_a_key_without_data()
    {
        Assert.Null(Create().Get<LoggingSettings>(LoggingSettings.StateKey));
    }

    [Theory]
    [InlineData("""{ "MinimumLevel": "Loud" }""")]
    [InlineData("""{ "FileEnabled": "yes" }""")]
    [InlineData("null")]
    public void Data_which_cannot_be_read_is_told_apart_from_no_data(string json)
    {
        WriteLoggingState(json);
        var stateService = Create();

        Assert.Throws<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        // The callers which only want usable data still get the answer "none".
        Assert.False(stateService.TryGet(LoggingSettings.StateKey, out LoggingSettings? _));
    }

    [Fact]
    public async Task Saving_new_data_keeps_the_file_which_could_not_be_read()
    {
        const string damaged = """{ "MinimumLevel": "Loud" }""";
        WriteLoggingState(damaged);
        var stateService = Create();
        Assert.Throws<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Save(LoggingSettings.StateKey, new LoggingSettings());

        Assert.Equal(damaged, File.ReadAllText(LoggingStatePath + ".damaged"));
        Assert.Equal([LoggingStatePath + ".damaged"], stateService.DamagedFiles);
        Assert.Equal(new LoggingSettings(), Create().Get<LoggingSettings>(LoggingSettings.StateKey));
    }

    [Fact]
    public async Task Data_which_could_not_be_read_is_not_written_again()
    {
        WriteLoggingState("""{ "MinimumLevel": "Loud" }""");
        var stateService = Create();
        Assert.Throws<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Write();

        var nextStart = Create();
        Assert.Null(nextStart.Get<LoggingSettings>(LoggingSettings.StateKey));
        Assert.Empty(nextStart.DamagedFiles);
    }

    [Fact]
    public async Task A_damaged_file_which_cannot_be_renamed_is_not_overwritten()
    {
        const string damaged = "{ damaged";
        WriteLoggingState(damaged);
        // A folder with the new name makes the renaming fail on every platform.
        Directory.CreateDirectory(LoggingStatePath + ".damaged");
        var stateService = Create();
        Assert.Null(stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Save(LoggingSettings.StateKey, new LoggingSettings());
        await stateService.Write();

        Assert.True(stateService.HasDataNotToSave);
        Assert.Equal(damaged, File.ReadAllText(LoggingStatePath));
    }

    string LoggingStatePath => Path.Combine(_folder, LoggingSettings.StateKey + ".json");

    StateService Create()
    {
        return new StateService(new JsonSerializerService(), _folder);
    }

    void WriteLoggingState(string json)
    {
        File.WriteAllText(LoggingStatePath, json);
    }
}
