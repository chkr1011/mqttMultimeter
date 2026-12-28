using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.State;

[TestClass]
public sealed class StateServiceTests
{
    sealed class SampleState
    {
        public string Name { get; set; } = string.Empty;

        public int Count { get; set; }
    }

    [TestMethod]
    public async Task WriteAndReload_PersistsStateFilesInDirectory()
    {
        using var tempDir = new TemporaryDirectory();
        var serializer = new JsonSerializerService();

        var writer = StateService.CreateForDirectory(serializer, tempDir.Path);
        writer.Saving += (_, e) => e.StateService.Set("Sample", new SampleState { Name = "Broker", Count = 3 });
        await writer.Write();

        Assert.IsTrue(File.Exists(tempDir.GetFilePath("Sample.json")));

        var reader = StateService.CreateForDirectory(serializer, tempDir.Path);
        var found = reader.TryGet<SampleState>("Sample", out var loaded);

        Assert.IsTrue(found);
        Assert.IsNotNull(loaded);
        Assert.AreEqual("Broker", loaded.Name);
        Assert.AreEqual(3, loaded.Count);
    }

    [TestMethod]
    public void TryGet_ReturnsFalse_WhenKeyDoesNotExist()
    {
        using var tempDir = new TemporaryDirectory();
        var service = StateService.CreateForDirectory(new JsonSerializerService(), tempDir.Path);

        var found = service.TryGet<SampleState>("Missing", out var loaded);

        Assert.IsFalse(found);
        Assert.IsNull(loaded);
        Assert.IsEmpty(service.DamagedFiles);
    }
}
