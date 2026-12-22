using System;
using System.Linq;
using DynamicData;
using mqttMultimeter.Extensions;
using Xunit;

namespace mqttMultimeter.Tests;

public sealed class CollectionTrimExtensionsTests
{
    [Fact]
    public void AddRangeAndTrim_keeps_the_newest_items_in_one_update()
    {
        using var list = new SourceList<int>();
        list.AddRange(Enumerable.Range(1, 5));

        var updates = 0;
        using var subscription = list.Connect().SkipInitial().Subscribe(_ => updates++);

        list.AddRangeAndTrim(Enumerable.Range(6, 3).ToList(), 4);

        Assert.Equal([5, 6, 7, 8], list.Items);
        Assert.Equal(1, updates);
    }
}
