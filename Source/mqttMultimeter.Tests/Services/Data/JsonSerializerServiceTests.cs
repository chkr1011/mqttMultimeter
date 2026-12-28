using System.Collections.Generic;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Data;

namespace mqttMultimeter.Tests.Services.Data;

[TestClass]
public sealed class JsonSerializerServiceTests
{
    sealed class SampleModel
    {
        public string Text { get; set; } = string.Empty;

        public List<string> Items { get; set; } = [];
    }

    [TestMethod]
    public void SerializeAndDeserialize_PreservesUnicodeCharactersWithoutEscaping()
    {
        var service = new JsonSerializerService();
        var model = new SampleModel
        {
            Text = "Hallo Welt / 你好世界",
            Items = ["a", "b"]
        };

        var json = service.SerializeToString(model);
        var restored = service.Deserialize<SampleModel>(json);

        Assert.Contains("你好世界", json);
        Assert.IsNotNull(restored);
        Assert.AreEqual(model.Text, restored.Text);
        CollectionAssert.AreEqual(model.Items, restored.Items);
    }

    [TestMethod]
    public void Format_IndentsCompactJson()
    {
        var service = new JsonSerializerService();

        var formatted = service.Format("{\"a\":1,\"b\":\"ok\"}");

        Assert.Contains("\n", formatted);
        Assert.Contains("\"a\": 1", formatted);
    }

    [TestMethod]
    public void Deserialize_ThrowsWhenNonNullableListIsNull()
    {
        var service = new JsonSerializerService();

        Assert.ThrowsExactly<JsonException>(() => service.Deserialize<SampleModel>("{\"Text\":\"x\",\"Items\":null}"));
    }
}
