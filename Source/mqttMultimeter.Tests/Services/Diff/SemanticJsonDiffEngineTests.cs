using mqttMultimeter.Services.Diff;

namespace mqttMultimeter.Tests.Services.Diff;

[TestClass]
public sealed class SemanticJsonDiffEngineTests
{
    [TestMethod]
    public void Compare_KeyOrderAndWhitespaceDifferences_ReportsNoSemanticChanges()
    {
        var left = "{\"b\":2,\"a\":1,\"nested\":{\"y\":true,\"x\":\"ok\"}}";
        var right = """
                    {
                      "a": 1,
                      "nested": {
                        "x": "ok",
                        "y": true
                      },
                      "b": 2
                    }
                    """;

        var result = SemanticJsonDiffEngine.Compare(left, right, null, CancellationToken.None);

        Assert.IsTrue(result.IsValidJsonPair);
        Assert.AreEqual(0, result.Changes.Count);
        Assert.AreEqual(result.CanonicalLeftJson, result.CanonicalRightJson);
    }

    [TestMethod]
    public void Compare_ModifiedAddedRemovedFields_DetectsAllWithNumericDelta()
    {
        var left = """{"temp": 20.0, "status": "idle", "legacy": true}""";
        var right = """{"temp": 22.0, "status": "running", "alert": "high"}""";

        var result = SemanticJsonDiffEngine.Compare(left, right, null, CancellationToken.None);

        Assert.IsTrue(result.IsValidJsonPair);
        Assert.AreEqual(4, result.Changes.Count);

        var added = result.Changes.Single(c => c.Path == "alert");
        Assert.AreEqual(JsonDiffEntryKind.Added, added.Kind);
        Assert.AreEqual("\"high\"", added.RightDisplay);

        var removed = result.Changes.Single(c => c.Path == "legacy");
        Assert.AreEqual(JsonDiffEntryKind.Removed, removed.Kind);
        Assert.AreEqual("true", removed.LeftDisplay);

        var temp = result.Changes.Single(c => c.Path == "temp");
        Assert.AreEqual(JsonDiffEntryKind.Modified, temp.Kind);
        Assert.IsTrue(temp.HasNumericDelta);
        Assert.AreEqual("+2 (+10%)", temp.NumericDeltaDisplay);

        var status = result.Changes.Single(c => c.Path == "status");
        Assert.AreEqual(JsonDiffEntryKind.Modified, status.Kind);
        Assert.IsFalse(status.HasNumericDelta);
    }

    [TestMethod]
    public void Compare_IgnoredFieldNamesAndPaths_OmitsVolatileFields()
    {
        var left = """
                   {
                     "timestamp": 1000,
                     "meta": { "seq": 1, "source": "plc-1" },
                     "devices": [
                       { "id": "d1", "lastSeen": "10:00", "temp": 21.0 },
                       { "id": "d2", "lastSeen": "10:00", "temp": 25.0 }
                     ]
                   }
                   """;

        var right = """
                    {
                      "timestamp": 2000,
                      "meta": { "seq": 2, "source": "plc-1" },
                      "devices": [
                        { "id": "d1", "lastSeen": "10:05", "temp": 21.0 },
                        { "id": "d2", "lastSeen": "10:05", "temp": 26.5 }
                      ]
                    }
                    """;

        var result = SemanticJsonDiffEngine.Compare(
            left,
            right,
            ["timestamp", "meta.seq", "$.devices[*].lastSeen"],
            CancellationToken.None);

        Assert.IsTrue(result.IsValidJsonPair);
        Assert.AreEqual(1, result.Changes.Count);
        Assert.AreEqual("devices[1].temp", result.Changes[0].Path);
        Assert.IsTrue(result.IgnoredFieldCount >= 4);
        Assert.IsFalse(result.CanonicalLeftJson.Contains("timestamp", StringComparison.Ordinal));
        Assert.IsFalse(result.CanonicalRightJson.Contains("lastSeen", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Compare_InvalidJson_ReturnsIsValidJsonPairFalse()
    {
        var result = SemanticJsonDiffEngine.Compare("plain text", "other text", null, CancellationToken.None);

        Assert.IsFalse(result.IsValidJsonPair);
        Assert.AreEqual(0, result.Changes.Count);
    }
}
