using System;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class BufferConverterTests
{
    [TestMethod]
    public void Convert_ReturnsEmpty_WhenBufferIsNullOrEmpty()
    {
        var converter = new BufferConverter("UTF-8", null, Encoding.UTF8.GetString);

        Assert.AreEqual(string.Empty, converter.Convert(null));
        Assert.AreEqual(string.Empty, converter.Convert([]));
    }

    [TestMethod]
    public void Convert_DelegatesToCallback_WhenBufferHasContent()
    {
        var converter = new BufferConverter("UTF-8", "json", Encoding.UTF8.GetString);

        var result = converter.Convert(Encoding.UTF8.GetBytes("{\"ok\":true}"));

        Assert.AreEqual("UTF-8", converter.Name);
        Assert.AreEqual("json", converter.Grammar);
        Assert.AreEqual("{\"ok\":true}", result);
    }

    [TestMethod]
    public void Constructor_ThrowsOnNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new BufferConverter(null!, null, Encoding.UTF8.GetString));
        Assert.ThrowsExactly<ArgumentNullException>(() => new BufferConverter("UTF-8", null, null!));
    }
}
