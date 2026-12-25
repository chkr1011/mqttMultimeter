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
}
