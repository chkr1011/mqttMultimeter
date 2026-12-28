using System.Buffers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Text;

namespace mqttMultimeter.Tests.Text;

[TestClass]
public sealed class Utf8PayloadDecoderTests
{
    [TestMethod]
    public void DecodeStrictOrNull_ReturnsDecodedStringForValidUtf8_AndNullForInvalidBytes()
    {
        var validBytes = Encoding.UTF8.GetBytes("{\"status\":\"ok\",\"temp\":\"21°C\"}");
        Assert.AreEqual("{\"status\":\"ok\",\"temp\":\"21°C\"}", Utf8PayloadDecoder.DecodeStrictOrNull(new ReadOnlySequence<byte>(validBytes)));

        byte[] invalidBytes = [0xFF, 0xFE, 0x00, 0x80];
        Assert.IsNull(Utf8PayloadDecoder.DecodeStrictOrNull(new ReadOnlySequence<byte>(invalidBytes)));
    }

    [TestMethod]
    public void DecodePreview_CollapsesWhitespaceTruncatesAndFlagsMalformedUtf8()
    {
        var multiline = Encoding.UTF8.GetBytes("{\n  \"sensor\":   \"kitchen\",\r\n  \"val\": 12\n}");
        Assert.AreEqual("{ \"sensor\": \"kitchen\", \"val\": 12 }", Utf8PayloadDecoder.DecodePreview(multiline));

        var longPayload = Encoding.UTF8.GetBytes(new string('a', 40));
        Assert.AreEqual(new string('a', 10) + "…", Utf8PayloadDecoder.DecodePreview(longPayload, maxByteCount: 1024, maxCharLength: 10));

        byte[] malformed = [0xC3, 0x28];
        Assert.AreEqual(Utf8PayloadDecoder.InvalidUtf8Marker, Utf8PayloadDecoder.DecodePreview(malformed));
    }

    [TestMethod]
    public void DecodePreview_SafelyTrimsMultiByteUtf8SplitAtByteLimit()
    {
        // '€' is 3 bytes in UTF-8 (E2 82 AC). Cutting at 5 bytes leaves 2 bytes of '€' at the end.
        var bytes = Encoding.UTF8.GetBytes("ab€cd");
        var preview = Utf8PayloadDecoder.DecodePreview(bytes, maxByteCount: 4, maxCharLength: 100);

        Assert.AreEqual("ab…", preview);
    }
}
