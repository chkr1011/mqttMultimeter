using System;
using System.IO;
using System.Text.Json;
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

    StateService Create()
    {
        return new StateService(new JsonSerializerService(), _folder);
    }

    void WriteLoggingState(string json)
    {
        File.WriteAllText(Path.Combine(_folder, LoggingSettings.StateKey + ".json"), json);
    }
}
