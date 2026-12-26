using System.Linq;
using DynamicData;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Extensions;

namespace mqttMultimeter.Tests.Extensions;

[TestClass]
public sealed class CollectionTrimExtensionsTests
{
    [TestMethod]
    public void AddRangeAndTrim_KeepsAllItems_WhenWithinMaxItems()
    {
        using var source = new SourceList<int>();

        source.AddRangeAndTrim([1, 2, 3], maxItems: 5);

        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, source.Items.ToArray());
    }

    [TestMethod]
    public void AddRangeAndTrim_RemovesOldestOverflowItems_WhenExceedingMaxItems()
    {
        using var source = new SourceList<int>();
        source.AddRangeAndTrim([1, 2, 3], maxItems: 4);

        source.AddRangeAndTrim([4, 5, 6], maxItems: 4);

        CollectionAssert.AreEqual(new[] { 3, 4, 5, 6 }, source.Items.ToArray());
    }

    [TestMethod]
    public void AddRangeAndTrim_AddsAndTrimsInOneUpdate()
    {
        using var source = new SourceList<int>();
        source.AddRange([1, 2, 3, 4, 5]);

        var updates = 0;
        using var subscription = source.Connect().SkipInitial().Subscribe(_ => updates++);

        source.AddRangeAndTrim([6, 7, 8], maxItems: 4);

        CollectionAssert.AreEqual(new[] { 5, 6, 7, 8 }, source.Items.ToArray());
        Assert.AreEqual(1, updates);
    }
}
