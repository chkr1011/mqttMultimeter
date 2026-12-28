using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class BinaryEncoderTests
{
    [TestMethod]
    public void GetString_ReturnsEmpty_WhenBufferIsNullOrEmpty()
    {
        Assert.AreEqual(string.Empty, BinaryEncoder.GetString(null));
        Assert.AreEqual(string.Empty, BinaryEncoder.GetString([]));
    }

    [TestMethod]
    public void GetString_EncodesBytesLeastSignificantBitFirst()
    {
        Assert.AreEqual("00000000", BinaryEncoder.GetString([0x00]));
        Assert.AreEqual("11111111", BinaryEncoder.GetString([0xFF]));
        Assert.AreEqual("10000000", BinaryEncoder.GetString([0x01]));
        Assert.AreEqual("10101010", BinaryEncoder.GetString([0x55]));
    }

    [TestMethod]
    public void GetString_ConcatenatesMultipleBytes()
    {
        var result = BinaryEncoder.GetString([0x01, 0x80]);

        Assert.AreEqual("1000000000000001", result);
    }
}
