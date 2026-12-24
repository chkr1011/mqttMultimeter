using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.State;

[TestClass]
public sealed class StateServiceDamagedFilesTests
{
    [TestMethod]
    public async Task Load_MovesCorruptJsonFileToDamagedBackup()
    {
        using var tempDir = new TemporaryDirectory();
        var corruptPath = tempDir.GetFilePath("Broken.json");
        await File.WriteAllTextAsync(corruptPath, "{ invalid json");

        var service = StateService.CreateForDirectory(new JsonSerializerService(), tempDir.Path);
        var found = service.TryGet<object>("Broken", out _);

        Assert.IsFalse(found);
        Assert.IsFalse(File.Exists(corruptPath));
        Assert.IsTrue(File.Exists(corruptPath + ".damaged"));
        Assert.HasCount(1, service.DamagedFiles);
    }

    [TestMethod]
    public async Task Load_IncrementsSuffix_WhenDamagedFileAlreadyExists()
    {
        using var tempDir = new TemporaryDirectory();
        var corruptPath = tempDir.GetFilePath("Broken.json");
        await File.WriteAllTextAsync(corruptPath + ".damaged", "previous backup");
        await File.WriteAllTextAsync(corruptPath, "{ invalid json");

        var service = StateService.CreateForDirectory(new JsonSerializerService(), tempDir.Path);
        _ = service.TryGet<object>("Broken", out _);

        Assert.IsTrue(File.Exists(corruptPath + ".damaged"));
        Assert.IsTrue(File.Exists(corruptPath + ".damaged2"));
    }
}
