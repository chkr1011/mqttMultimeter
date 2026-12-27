using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;

namespace mqttMultimeter.Tests.Services.State;

[TestClass]
public sealed class StateServiceGetAndSaveTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("mqttMultimeter-state-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public void Get_reads_the_stored_data()
    {
        WriteLoggingState("""{ "MinimumLevel": "Warning" }""");

        var settings = Create().Get<LoggingSettings>(LoggingSettings.StateKey);

        Assert.AreEqual(new LoggingSettings { MinimumLevel = LogLevel.Warning }, settings);
    }

    [TestMethod]
    public void Get_returns_null_for_a_key_without_data()
    {
        Assert.IsNull(Create().Get<LoggingSettings>(LoggingSettings.StateKey));
    }

    [TestMethod]
    [DataRow("""{ "MinimumLevel": "Loud" }""")]
    [DataRow("""{ "FileEnabled": "yes" }""")]
    [DataRow("null")]
    public void Data_which_cannot_be_read_is_told_apart_from_no_data(string json)
    {
        WriteLoggingState(json);
        var stateService = Create();

        Assert.ThrowsExactly<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        // The callers which only want usable data still get the answer "none".
        Assert.IsFalse(stateService.TryGet(LoggingSettings.StateKey, out LoggingSettings? _));
    }

    [TestMethod]
    public async Task Saving_new_data_keeps_the_file_which_could_not_be_read()
    {
        const string damaged = """{ "MinimumLevel": "Loud" }""";
        WriteLoggingState(damaged);
        var stateService = Create();
        Assert.ThrowsExactly<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Save(LoggingSettings.StateKey, new LoggingSettings());

        Assert.AreEqual(damaged, File.ReadAllText(LoggingStatePath + ".damaged"));
        CollectionAssert.AreEqual(new[] { LoggingStatePath + ".damaged" }, stateService.DamagedFiles.ToArray());
        Assert.AreEqual(new LoggingSettings(), Create().Get<LoggingSettings>(LoggingSettings.StateKey));
    }

    [TestMethod]
    public async Task Data_which_could_not_be_read_is_not_written_again()
    {
        WriteLoggingState("""{ "MinimumLevel": "Loud" }""");
        var stateService = Create();
        Assert.ThrowsExactly<JsonException>(() => stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Write();

        var nextStart = Create();
        Assert.IsNull(nextStart.Get<LoggingSettings>(LoggingSettings.StateKey));
        Assert.IsEmpty(nextStart.DamagedFiles);
    }

    [TestMethod]
    public async Task A_damaged_file_which_cannot_be_renamed_is_not_overwritten()
    {
        const string damaged = "{ damaged";
        WriteLoggingState(damaged);
        // A folder with the new name makes the renaming fail on every platform.
        Directory.CreateDirectory(LoggingStatePath + ".damaged");
        var stateService = Create();
        Assert.IsNull(stateService.Get<LoggingSettings>(LoggingSettings.StateKey));

        await stateService.Save(LoggingSettings.StateKey, new LoggingSettings());
        await stateService.Write();

        Assert.IsTrue(stateService.HasDataNotToSave);
        Assert.AreEqual(damaged, File.ReadAllText(LoggingStatePath));
    }

    string LoggingStatePath => Path.Combine(_folder, LoggingSettings.StateKey + ".json");

    StateService Create()
    {
        return StateService.CreateForDirectory(new JsonSerializerService(), _folder);
    }

    void WriteLoggingState(string json)
    {
        File.WriteAllText(LoggingStatePath, json);
    }
}
