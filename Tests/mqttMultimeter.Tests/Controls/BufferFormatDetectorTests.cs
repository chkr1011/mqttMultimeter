using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class BufferFormatDetectorTests
{
    [TestMethod]
    public void DetectBestFormat_DetectsJsonObjectAndArray()
    {
        Assert.AreEqual("JSON", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("{\"temp\": 22.5}")));
        Assert.AreEqual("JSON", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("  [1, 2, 3] \n")));
    }

    [TestMethod]
    public void DetectBestFormat_DetectsXml()
    {
        Assert.AreEqual("XML", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("<sensor><temp>22.5</temp></sensor>")));
        Assert.AreEqual("XML", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><root/>")));
    }

    [TestMethod]
    public void DetectBestFormat_DetectsImagesByMagicBytes()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        byte[] gif = Encoding.ASCII.GetBytes("GIF89a\0\0");
        byte[] webp = Encoding.ASCII.GetBytes("RIFF1234WEBP");

        Assert.AreEqual("Picture", BufferFormatDetector.DetectBestFormat(png));
        Assert.AreEqual("Picture", BufferFormatDetector.DetectBestFormat(jpeg));
        Assert.AreEqual("Picture", BufferFormatDetector.DetectBestFormat(gif));
        Assert.AreEqual("Picture", BufferFormatDetector.DetectBestFormat(webp));
    }

    [TestMethod]
    public void DetectBestFormat_FallsBackToUtf8ForPlainOrMalformedStructuredText()
    {
        Assert.AreEqual("UTF-8", BufferFormatDetector.DetectBestFormat(null));
        Assert.AreEqual("UTF-8", BufferFormatDetector.DetectBestFormat([]));
        Assert.AreEqual("UTF-8", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("hello world")));
        Assert.AreEqual("UTF-8", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("{not valid json}")));
        Assert.AreEqual("UTF-8", BufferFormatDetector.DetectBestFormat(Encoding.UTF8.GetBytes("<unclosed")));
    }

    [TestMethod]
    public void DetectBestFormat_DetectsRawForBinaryData()
    {
        byte[] binaryWithNull = [0x01, 0x02, 0x00, 0x04];
        byte[] invalidUtf8 = [0xFF, 0xFE, 0x80, 0x90];

        Assert.AreEqual("RAW", BufferFormatDetector.DetectBestFormat(binaryWithNull));
        Assert.AreEqual("RAW", BufferFormatDetector.DetectBestFormat(invalidUtf8));
    }
}
