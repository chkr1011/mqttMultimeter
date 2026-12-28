using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Services.Data;

namespace mqttMultimeter.Tests.Pages.Connection.Export;

[TestClass]
public sealed class ConnectionExportServiceImportTests
{
    readonly ConnectionExportService _service = new(new JsonSerializerService());

    static MemoryStream CreateStream(string content)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(content));
    }

    [TestMethod]
    public async Task ImportAsync_ParsesConnectionPageStateFormat()
    {
        using var stream = CreateStream("""
            {
              "Connections": [
                { "Name": "Broker 1", "Host": "broker1.local", "Port": 1883 }
              ]
            }
            """);

        var state = await _service.ImportAsync(stream);

        Assert.HasCount(1, state.Connections);
        Assert.AreEqual("Broker 1", state.Connections[0].Name);
        Assert.AreEqual("broker1.local", state.Connections[0].Host);
    }

    [TestMethod]
    public async Task ImportAsync_ParsesJsonArrayAndSingleConnectionObject()
    {
        using var arrayStream = CreateStream("""[{ "Name": "ArrayBroker", "Host": "arr.local" }]""");
        var arrayState = await _service.ImportAsync(arrayStream);
        Assert.HasCount(1, arrayState.Connections);
        Assert.AreEqual("ArrayBroker", arrayState.Connections[0].Name);

        using var singleStream = CreateStream("""{ "Name": "SingleBroker", "Host": "single.local" }""");
        var singleState = await _service.ImportAsync(singleStream);
        Assert.HasCount(1, singleState.Connections);
        Assert.AreEqual("SingleBroker", singleState.Connections[0].Name);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{ not valid json")]
    [DataRow("""{ "Unrelated": 123 }""")]
    public async Task ImportAsync_ThrowsInvalidDataException_ForInvalidInput(string content)
    {
        using var stream = CreateStream(content);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => _service.ImportAsync(stream));
    }
}
