using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class HexEncoderTests
{
    [TestMethod]
    public void GetString_ReturnsEmpty_WhenBufferIsNullOrEmpty()
    {
        Assert.AreEqual(string.Empty, HexEncoder.GetString(null));
        Assert.AreEqual(string.Empty, HexEncoder.GetString([]));
    }

    [TestMethod]
    public void GetString_EncodesBytesAsLowercaseTwoDigitHex()
    {
        var result = HexEncoder.GetString([0x00, 0x0A, 0x7F, 0xFF]);

        Assert.AreEqual("000a7fff", result);
    }
}
