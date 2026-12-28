using System.Collections.ObjectModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Extensions;

namespace mqttMultimeter.Tests.Extensions;

[TestClass]
public sealed class ObservableCollectionSyncExtensionsTests
{
    sealed record Item(string Id);

    [TestMethod]
    public void SyncOrderInPlace_PreservesReferenceIdentityWhileReorderingInsertingAndRemoving()
    {
        var a = new Item("A");
        var b = new Item("B");
        var c = new Item("C");
        var d = new Item("D");

        var collection = new ObservableCollection<Item> { a, b, c };
        var resetRaised = false;
        collection.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                resetRaised = true;
            }
        };

        collection.SyncOrderInPlace([c, d, a]);

        Assert.IsFalse(resetRaised, "Non-empty sync should move/insert/remove without raising Reset.");
        Assert.HasCount(3, collection);
        Assert.AreSame(c, collection[0]);
        Assert.AreSame(d, collection[1]);
        Assert.AreSame(a, collection[2]);
    }

    [TestMethod]
    public void SyncOrderInPlace_ClearsWhenDesiredIsEmpty()
    {
        var collection = new ObservableCollection<Item> { new("A") };
        collection.SyncOrderInPlace([]);

        Assert.IsEmpty(collection);
    }
}
