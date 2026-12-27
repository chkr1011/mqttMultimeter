using System.Text;
using Avalonia.Platform.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class BufferEditorFileLoadingTests
{
    [TestMethod]
    public async Task ReadLoadedFileBufferAsync_ReturnsLocalPathWithoutOpeningStream_WhenIsPathIsTrue()
    {
        var expectedUri = OperatingSystem.IsWindows()
            ? new Uri("file:///C:/temp/payload.bin")
            : new Uri("file:///run/user/1000/doc/abc123/payload.bin");

        var fileMock = new Mock<IStorageFile>(MockBehavior.Strict);
        fileMock.SetupGet(f => f.Path).Returns(expectedUri);

        var result = await BufferEditor.ReadLoadedFileBufferAsync(fileMock.Object, isPath: true);

        Assert.AreEqual(expectedUri.LocalPath, result);
        fileMock.Verify(f => f.OpenReadAsync(), Times.Never);
    }

    [TestMethod]
    public async Task ReadLoadedFileBufferAsync_ReadsTextContent_WhenIsPathIsFalse()
    {
        const string expectedPayload = "{\"temperature\":21.5}";
        var fileMock = new Mock<IStorageFile>(MockBehavior.Strict);
        fileMock
            .Setup(f => f.OpenReadAsync())
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(expectedPayload)));

        var result = await BufferEditor.ReadLoadedFileBufferAsync(fileMock.Object, isPath: false);

        Assert.AreEqual(expectedPayload, result);
        fileMock.Verify(f => f.OpenReadAsync(), Times.Once);
    }

    [TestMethod]
    public void GetLoadFileTypeFilters_PrioritizesAllFiles_WhenIsPathIsTrue()
    {
        var pathFilters = BufferEditor.GetLoadFileTypeFilters(isPath: true);
        var textFilters = BufferEditor.GetLoadFileTypeFilters(isPath: false);

        Assert.AreEqual("All files", pathFilters[0].Name);
        Assert.AreEqual("JSON files", textFilters[0].Name);
    }
}
