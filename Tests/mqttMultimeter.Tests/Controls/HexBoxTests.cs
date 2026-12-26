using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class HexBoxTests
{
    [TestMethod]
    public void CaretConversions_RoundTripAcrossMultipleRows()
    {
        const int bufferLength = 40;

        for (var offset = 0; offset < bufferLength; offset++)
        {
            var hexCaret = HexBox.ByteOffsetToHexCaret(offset);
            var previewCaret = HexBox.ByteOffsetToPreviewCaret(offset);

            Assert.AreEqual(offset, HexBox.HexCaretToByteOffset(hexCaret, bufferLength));
            Assert.AreEqual(offset, HexBox.HexCaretToByteOffset(hexCaret + 1, bufferLength));
            Assert.AreEqual(offset, HexBox.PreviewCaretToByteOffset(previewCaret, bufferLength));
        }
    }

    [TestMethod]
    public void CaretConversions_ClampOutOfRangeValues()
    {
        Assert.AreEqual(0, HexBox.HexCaretToByteOffset(10, 0));
        Assert.AreEqual(0, HexBox.PreviewCaretToByteOffset(10, 0));
        Assert.AreEqual(4, HexBox.HexCaretToByteOffset(999, 5));
        Assert.AreEqual(4, HexBox.PreviewCaretToByteOffset(999, 5));
    }
}
