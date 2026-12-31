using mqttMultimeter.Services.Diff;

namespace mqttMultimeter.Tests.Services.Diff;

[TestClass]
public sealed class HexDiffEngineTests
{
    [TestMethod]
    public void Compare_IdenticalBuffers_HasZeroChanges()
    {
        byte[] data = [0x01, 0x02, 0x03, 0xFF];

        var result = HexDiffEngine.Compare(data, [.. data], CancellationToken.None);

        Assert.AreEqual(1, result.Rows.Count);
        Assert.AreEqual(0, result.ChangedByteCount);
        Assert.AreEqual(0, result.HunkCount);
        Assert.AreEqual(0, result.LengthDelta);
        Assert.IsFalse(result.Rows[0].HasDifferences);
    }

    [TestMethod]
    public void Compare_ModifiedAndAddedBytes_MarksOffsetsAndLengthDelta()
    {
        byte[] left = [0x00, 0x10, 0x20, 0x30];
        byte[] right = [0x00, 0x99, 0x20, 0x30, 0xAA, 0xBB];

        var result = HexDiffEngine.Compare(left, right, CancellationToken.None);

        Assert.AreEqual(1, result.Rows.Count);
        Assert.AreEqual(3, result.ChangedByteCount);
        Assert.AreEqual(1, result.HunkCount);
        Assert.AreEqual(2, result.LengthDelta);
        Assert.IsTrue(result.Rows[0].HasDifferences);

        Assert.AreEqual(HexByteDiffKind.Unchanged, result.Rows[0].LeftCells[0].Kind);
        Assert.AreEqual(HexByteDiffKind.Modified, result.Rows[0].LeftCells[1].Kind);
        Assert.AreEqual(HexByteDiffKind.Modified, result.Rows[0].RightCells[1].Kind);
        Assert.AreEqual(HexByteDiffKind.Empty, result.Rows[0].LeftCells[4].Kind);
        Assert.AreEqual(HexByteDiffKind.Added, result.Rows[0].RightCells[4].Kind);
        Assert.AreEqual(HexByteDiffKind.Added, result.Rows[0].RightCells[5].Kind);
    }

    [TestMethod]
    public void Compare_MultipleSeparatedRowDiffs_CountsDistinctHunks()
    {
        var left = new byte[48];
        var right = new byte[48];
        right[2] = 0x42;
        right[35] = 0x77;

        var result = HexDiffEngine.Compare(left, right, CancellationToken.None);

        Assert.AreEqual(3, result.Rows.Count);
        Assert.AreEqual(2, result.ChangedByteCount);
        Assert.AreEqual(2, result.HunkCount);
        Assert.AreEqual(0, result.Rows[0].HunkIndex);
        Assert.AreEqual(-1, result.Rows[1].HunkIndex);
        Assert.AreEqual(1, result.Rows[2].HunkIndex);
    }
}
