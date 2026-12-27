using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class ByteSizeFormatterTests
{
    [TestMethod]
    [DataRow(0d, "0 B")]
    [DataRow(512d, "512 B")]
    [DataRow(1536d, "1.5 KB")]
    [DataRow(1048576d, "1 MB")]
    [DataRow(1610612736d, "1.5 GB")]
    public void FormatBytes_ScalesUnitsAppropriately(double bytes, string expected)
    {
        Assert.AreEqual(expected, ByteSizeFormatter.FormatBytes(bytes));
    }

    [TestMethod]
    public void FormatExactBytes_IncludesExactCountAndScaledUnit()
    {
        Assert.AreEqual("0 bytes", ByteSizeFormatter.FormatExactBytes(0));
        Assert.AreEqual("1 byte", ByteSizeFormatter.FormatExactBytes(1));
        Assert.AreEqual("2,048 bytes (2.00 KiB)", ByteSizeFormatter.FormatExactBytes(2048));
        Assert.AreEqual("1,048,576 bytes (1.00 MiB)", ByteSizeFormatter.FormatExactBytes(1024L * 1024L));
    }

    [TestMethod]
    public void FormatCompactBytes_FormatsAcrossAllTiers()
    {
        Assert.AreEqual("900 B", ByteSizeFormatter.FormatCompactBytes(900));
        Assert.AreEqual("2.5 KB", ByteSizeFormatter.FormatCompactBytes(2560));
        Assert.AreEqual("2.5 MB", ByteSizeFormatter.FormatCompactBytes((long)(2.5 * 1024 * 1024)));
    }
}
