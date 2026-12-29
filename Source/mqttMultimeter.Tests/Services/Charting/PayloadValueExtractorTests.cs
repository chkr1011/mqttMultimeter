using System.Text;
using mqttMultimeter.Services.Charting;

namespace mqttMultimeter.Tests.Services.Charting;

[TestClass]
public sealed class PayloadValueExtractorTests
{
    [TestMethod]
    public void TryExtractValue_ScalarNumber_ExtractsDouble()
    {
        var payload = Encoding.UTF8.GetBytes("23.75");

        var ok = PayloadValueExtractor.TryExtractValue(payload, null, null, out var value, out var kind, out _);

        Assert.IsTrue(ok);
        Assert.AreEqual(23.75, value, 1e-6);
        Assert.AreEqual(PlottableFieldKind.Number, kind);
    }

    [TestMethod]
    public void TryExtractValue_ScalarBooleanAndStates_MapsToDiscreteLevels()
    {
        var mapper = new DiscreteStateMapper();

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(Encoding.UTF8.GetBytes("OFF"), null, mapper, out var offVal, out var offKind, out _));
        Assert.AreEqual(0.0, offVal);
        Assert.AreEqual(PlottableFieldKind.DiscreteState, offKind);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(Encoding.UTF8.GetBytes("ON"), null, mapper, out var onVal, out _, out _));
        Assert.AreEqual(1.0, onVal);
        Assert.AreEqual("ON (1)", mapper.FormatLevel(onVal));

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(Encoding.UTF8.GetBytes("heating"), null, mapper, out var heatVal, out _, out _));
        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(Encoding.UTF8.GetBytes("cooling"), null, mapper, out var coolVal, out _, out _));
        Assert.AreNotEqual(heatVal, coolVal);
        StringAssert.Contains(mapper.FormatLevel(heatVal), "heating");
    }

    [TestMethod]
    public void TryExtractValue_NestedJsonPathAndArrayAndBracketKey_ResolvesCorrectly()
    {
        var json = Encoding.UTF8.GetBytes("""
            {
              "sensors": { "temp": 21.5, "online": true },
              "devices": [
                { "power": "120.5" },
                { "power": 340.2 }
              ],
              "metrics": { "cpu.load": 0.42 }
            }
            """);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "$.sensors.temp", null, out var temp, out _, out _));
        Assert.AreEqual(21.5, temp, 1e-6);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "sensors.online", null, out var online, out var boolKind, out _));
        Assert.AreEqual(1.0, online);
        Assert.AreEqual(PlottableFieldKind.Boolean, boolKind);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "devices[0].power", null, out var p0, out _, out _));
        Assert.AreEqual(120.5, p0, 1e-6);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "devices[1].power", null, out var p1, out _, out _));
        Assert.AreEqual(340.2, p1, 1e-6);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "metrics['cpu.load']", null, out var cpu, out _, out _));
        Assert.AreEqual(0.42, cpu, 1e-6);
    }

    [TestMethod]
    public void DiscoverPlottableFields_FindsNumbersBooleansAndWellKnownStates()
    {
        var json = Encoding.UTF8.GetBytes("""
            {
              "temp": 22.4,
              "active": true,
              "relay": "ON",
              "note": "some free text description",
              "nested": { "voltage": "3.31" }
            }
            """);

        var fields = PayloadValueExtractor.DiscoverPlottableFields(json);

        Assert.AreEqual(4, fields.Count);
        Assert.IsTrue(fields.Any(f => f.JsonPath == "$.temp" && f.Kind == PlottableFieldKind.Number));
        Assert.IsTrue(fields.Any(f => f.JsonPath == "$.active" && f.Kind == PlottableFieldKind.Boolean));
        Assert.IsTrue(fields.Any(f => f.JsonPath == "$.relay" && f.Kind == PlottableFieldKind.DiscreteState));
        Assert.IsTrue(fields.Any(f => f.JsonPath == "$.nested.voltage" && f.Kind == PlottableFieldKind.Number));
    }

    [TestMethod]
    public void TryExtractValue_JsonNetFilterAndRecursiveDescent_ResolvesValues()
    {
        var json = Encoding.UTF8.GetBytes("""
            {
              "devices": [
                { "id": "pump1", "power": 110.5 },
                { "id": "pump2", "power": 245.0 }
              ],
              "deep": { "node": { "voltage": 12.4 } }
            }
            """);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "$.devices[?(@.id == 'pump2')].power", null, out var power, out _, out _));
        Assert.AreEqual(245.0, power, 1e-6);

        Assert.IsTrue(PayloadValueExtractor.TryExtractValue(json, "$..voltage", null, out var voltage, out _, out _));
        Assert.AreEqual(12.4, voltage, 1e-6);

        var previewMatch = PayloadValueExtractor.EvaluateJsonPathPreview(json, "$.devices[?(@.id == 'pump1')].power");
        Assert.IsTrue(previewMatch.IsMatched);
        Assert.AreEqual(110.5, previewMatch.NumericValue!.Value, 1e-6);

        var previewMiss = PayloadValueExtractor.EvaluateJsonPathPreview(json, "$.devices[?(@.id == 'unknown')].power");
        Assert.IsFalse(previewMiss.IsMatched);
    }
}
