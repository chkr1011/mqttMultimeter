using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class HexDataInspectorSnapshotTests
{
    [TestMethod]
    public void FromBuffer_DecodesScalarAndBitRepresentationsAndHandlesShortTail()
    {
        byte[] buffer = [0x41, 0x01, 0x00, 0x00];

        var first = HexDataInspectorSnapshot.FromBuffer(buffer, offset: 0);
        Assert.AreEqual("4", first.Length);
        Assert.AreEqual("0", first.Offset);
        Assert.AreEqual("3", first.Remaining);
        Assert.AreEqual("41", first.Hex);
        Assert.AreEqual("0100.0001", first.Binary8Bit);
        Assert.AreEqual("True", first.Boolean);
        Assert.AreEqual("65", first.Int8);
        Assert.AreEqual("321", first.Int16);
        Assert.AreEqual("A", first.Ascii);
        Assert.AreEqual(string.Empty, first.Int64);

        var last = HexDataInspectorSnapshot.FromBuffer(buffer, offset: 3);
        Assert.AreEqual("0", last.Remaining);
        Assert.AreEqual("0000.0000", last.Binary8Bit);
        Assert.AreEqual("False", last.Boolean);
        Assert.AreEqual(string.Empty, last.Int16);
    }
}
