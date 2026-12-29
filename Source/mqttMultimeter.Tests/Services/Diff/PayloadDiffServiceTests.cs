using System.Text;
using Google.Protobuf;
using MessagePack;
using mqttMultimeter.Services.Diff;
using Org.Eclipse.Tahu.Protobuf;

namespace mqttMultimeter.Tests.Services.Diff;

[TestClass]
public sealed class PayloadDiffServiceTests
{
    static PayloadDiffInput MakeInput(string text, string label = "msg") =>
        new("sensors/room1", DateTime.UtcNow, Encoding.UTF8.GetBytes(text), label);

    [TestMethod]
    public async Task ComputeDiffAsync_JsonPayloadsWithIgnoredField_BecomesIdentical()
    {
        var left = MakeInput("""{"temp": 21.5, "timestamp": 100}""", "Left");
        var right = MakeInput("""{"timestamp": 200, "temp": 21.5}""", "Right");

        var options = new PayloadDiffOptions(
            FormatName: "Auto",
            SemanticJson: true,
            IgnoredJsonFields: ["timestamp"]);

        var result = await PayloadDiffService.ComputeDiffAsync(left, right, options);

        Assert.IsTrue(result.Summary.IsJson);
        Assert.IsTrue(result.Summary.IsIdentical);
        Assert.AreEqual(0, result.JsonChanges.Count);
        Assert.AreEqual(1, result.Summary.IgnoredJsonFieldCount);
    }

    [TestMethod]
    public async Task ComputeDiffAsync_BinaryPayloads_SelectsBinaryHexDiff()
    {
        var left = new PayloadDiffInput("bin/frame", DateTime.UtcNow, [0x00, 0xFF, 0x01, 0x02], "L");
        var right = new PayloadDiffInput("bin/frame", DateTime.UtcNow, [0x00, 0xFE, 0x01, 0x02], "R");

        var result = await PayloadDiffService.ComputeDiffAsync(left, right, new PayloadDiffOptions());

        Assert.IsTrue(result.Summary.IsBinary);
        Assert.IsFalse(result.Summary.IsIdentical);
        Assert.AreEqual(1, result.Summary.HexChangedByteCount);
        Assert.AreEqual(1, result.HexRows.Count);
    }

    [TestMethod]
    public async Task ComputeDiffAsync_MessagePackAsJson_ProducesSemanticJsonDiff()
    {
        var leftBytes = MessagePackSerializer.ConvertFromJson("""{"temp": 20, "seq": 1}""");
        var rightBytes = MessagePackSerializer.ConvertFromJson("""{"temp": 25, "seq": 2}""");

        var left = new PayloadDiffInput("mp/sensor", DateTime.UtcNow, leftBytes, "L");
        var right = new PayloadDiffInput("mp/sensor", DateTime.UtcNow, rightBytes, "R");

        var options = new PayloadDiffOptions(
            FormatName: "MessagePack as JSON",
            SemanticJson: true,
            IgnoredJsonFields: ["seq"]);

        var result = await PayloadDiffService.ComputeDiffAsync(left, right, options);

        Assert.IsTrue(result.Summary.IsJson);
        Assert.AreEqual(1, result.JsonChanges.Count);
        Assert.AreEqual("temp", result.JsonChanges[0].Path);
    }

    [TestMethod]
    public async Task ComputeDiffAsync_SparkplugB_DecodesToSemanticJsonDiff()
    {
        var leftPayload = new Payload
        {
            Timestamp = 1000,
            Seq = 1
        };
        leftPayload.Metrics.Add(new Payload.Types.Metric { Name = "Temperature", FloatValue = 21.5f });

        var rightPayload = new Payload
        {
            Timestamp = 2000,
            Seq = 2
        };
        rightPayload.Metrics.Add(new Payload.Types.Metric { Name = "Temperature", FloatValue = 23.0f });

        var result = await PayloadDiffService.ComputeDiffAsync(
            new PayloadDiffInput("spBv1.0/g/DDATA/n/d", DateTime.UtcNow, leftPayload.ToByteArray(), "L"),
            new PayloadDiffInput("spBv1.0/g/DDATA/n/d", DateTime.UtcNow, rightPayload.ToByteArray(), "R"),
            new PayloadDiffOptions(FormatName: "Sparkplug B", SemanticJson: true, IgnoredJsonFields: ["Timestamp", "Seq"]));

        Assert.IsTrue(result.Summary.IsJson);
        Assert.AreEqual(1, result.JsonChanges.Count);
        StringAssert.Contains(result.JsonChanges[0].Path, "FloatValue");
    }

    [TestMethod]
    public async Task ComputeDiffAsync_Base64UnwrapJson_DecodesAndDiffs()
    {
        var leftB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"state":"off"}"""));
        var rightB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"state":"on"}"""));

        var result = await PayloadDiffService.ComputeDiffAsync(
            MakeInput(leftB64, "L"),
            MakeInput(rightB64, "R"),
            new PayloadDiffOptions(FormatName: "Auto", UseBase64PreDecoding: true));

        Assert.IsTrue(result.Summary.IsJson);
        Assert.AreEqual(1, result.JsonChanges.Count);
        Assert.AreEqual("state", result.JsonChanges[0].Path);
    }

    [TestMethod]
    public async Task ComputeDiffAsync_LargeText_CollapsesAndExpandsUnchangedContext()
    {
        var leftLines = Enumerable.Range(1, 30).Select(i => $"line-{i:00}").ToArray();
        var rightLines = (string[])leftLines.Clone();
        rightLines[15] = "line-16-MODIFIED";

        var left = MakeInput(string.Join("\n", leftLines), "L");
        var right = MakeInput(string.Join("\n", rightLines), "R");

        var collapsed = await PayloadDiffService.ComputeDiffAsync(
            left,
            right,
            new PayloadDiffOptions(CollapseUnchanged: true, ContextLines: 2));

        Assert.IsTrue(collapsed.UnifiedLines.Any(l => l.Kind == DiffLineKind.CollapsedContext));
        Assert.IsTrue(collapsed.SideBySideRows.Any(r => r.IsCollapsed));

        var collapsedGroupIds = collapsed.UnifiedLines
            .Where(l => l.Kind == DiffLineKind.CollapsedContext)
            .Select(l => l.CollapsedGroupId)
            .ToHashSet();

        var expanded = await PayloadDiffService.ComputeDiffAsync(
            left,
            right,
            new PayloadDiffOptions(CollapseUnchanged: true, ContextLines: 2, ExpandedCollapsedGroups: collapsedGroupIds));

        Assert.IsFalse(expanded.UnifiedLines.Any(l => l.Kind == DiffLineKind.CollapsedContext));
    }

    [TestMethod]
    public async Task FormatDiffForClipboard_ProducesReadableUnifiedAndJsonOutput()
    {
        var left = MakeInput("""{"temp": 10}""", "Baseline");
        var right = MakeInput("""{"temp": 15}""", "Target");
        var result = await PayloadDiffService.ComputeDiffAsync(left, right, new PayloadDiffOptions());

        var jsonClipboard = PayloadDiffService.FormatDiffForClipboard(left, right, result, PayloadDiffViewMode.SemanticJson);
        var unifiedClipboard = PayloadDiffService.FormatDiffForClipboard(left, right, result, PayloadDiffViewMode.Unified);

        StringAssert.Contains(jsonClipboard, "~ temp: 10 -> 15 [+5 (+50%)]");
        StringAssert.Contains(unifiedClipboard, "--- Baseline");
        StringAssert.Contains(unifiedClipboard, "+++ Target");
    }
}
