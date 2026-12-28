using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Common;

namespace mqttMultimeter.Tests.Common;

[TestClass]
public sealed class PageItemsViewModelTests
{
    [TestMethod]
    public void MoveItemUp_MovesItemAndPreservesSelection()
    {
        var items = new PageItemsViewModel<string>();
        items.Collection.Add("first");
        items.Collection.Add("second");
        items.SelectedItem = "second";

        items.MoveItemUp("second");

        CollectionAssert.AreEqual(new[] { "second", "first" }, items.Collection.ToArray());
        Assert.AreEqual("second", items.SelectedItem);
    }

    [TestMethod]
    public void MoveItemDown_IgnoresBoundaryAndMovesMiddleItem()
    {
        var items = new PageItemsViewModel<string>();
        items.Collection.Add("first");
        items.Collection.Add("second");

        items.MoveItemDown("second");
        CollectionAssert.AreEqual(new[] { "first", "second" }, items.Collection.ToArray());

        items.MoveItemDown("first");
        CollectionAssert.AreEqual(new[] { "second", "first" }, items.Collection.ToArray());
    }

    [TestMethod]
    public void RemoveItem_SelectsPreviousItem_WhenNotFirst()
    {
        var items = new PageItemsViewModel<string>();
        items.Collection.Add("first");
        items.Collection.Add("second");
        items.SelectedItem = "second";

        items.RemoveItem("second");

        CollectionAssert.AreEqual(new[] { "first" }, items.Collection.ToArray());
        Assert.AreEqual("first", items.SelectedItem);
    }

    [TestMethod]
    public void Clear_RemovesAllItemsAndClearsSelection()
    {
        var items = new PageItemsViewModel<string>();
        items.Collection.Add("first");
        items.SelectedItem = "first";

        items.Clear();

        Assert.IsEmpty(items.Collection);
        Assert.IsNull(items.SelectedItem);
    }
}
