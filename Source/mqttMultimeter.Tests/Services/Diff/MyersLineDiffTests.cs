using mqttMultimeter.Services.Diff;

namespace mqttMultimeter.Tests.Services.Diff;

[TestClass]
public sealed class MyersLineDiffTests
{
    [TestMethod]
    public void ComputeInlineSegments_IdenticalLines_ReturnsUnchangedSegment()
    {
        var (left, right) = MyersLineDiff.ComputeInlineSegments("temperature: 21.4", "temperature: 21.4", CancellationToken.None);

        Assert.AreEqual(1, left.Count);
        Assert.AreEqual(1, right.Count);
        Assert.IsFalse(left[0].IsHighlighted);
        Assert.AreEqual("temperature: 21.4", left[0].Text);
    }

    [TestMethod]
    public void ComputeInlineSegments_ValueChanged_HighlightsOnlyChangedToken()
    {
        var (left, right) = MyersLineDiff.ComputeInlineSegments(
            "  \"temp\": 21.4,",
            "  \"temp\": 22.1,",
            CancellationToken.None);

        Assert.IsTrue(left.Any(s => s.IsHighlighted && s.Text.Contains("21.4", StringComparison.Ordinal)));
        Assert.IsTrue(right.Any(s => s.IsHighlighted && s.Text.Contains("22.1", StringComparison.Ordinal)));
        Assert.IsTrue(left.Any(s => !s.IsHighlighted && s.Text.Contains("\"temp\"", StringComparison.Ordinal)));
        Assert.IsTrue(right.Any(s => !s.IsHighlighted && s.Text.Contains("\"temp\"", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ComputeInlineSegments_EmptyLeft_HighlightsFullRight()
    {
        var (left, right) = MyersLineDiff.ComputeInlineSegments(string.Empty, "added", CancellationToken.None);

        Assert.AreEqual(0, left.Count);
        Assert.AreEqual(1, right.Count);
        Assert.IsTrue(right[0].IsHighlighted);
        Assert.AreEqual("added", right[0].Text);
    }

    [TestMethod]
    public void ComputeInlineSegments_RespectsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            MyersLineDiff.ComputeInlineSegments("a b c d e", "x y z w q", cts.Token));
    }
}
