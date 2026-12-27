using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class VersionDisplayFormatterTests
{
    [TestMethod]
    [DataRow(null, "")]
    [DataRow("   ", "")]
    [DataRow("2026.12.0", "v2026.12.0")]
    [DataRow("v2026.12.0", "v2026.12.0")]
    [DataRow("V1.2.3", "V1.2.3")]
    public void FormatWithPrefix_NormalizesLeadingV(string? input, string expected)
    {
        Assert.AreEqual(expected, VersionDisplayFormatter.FormatWithPrefix(input));
    }
}
