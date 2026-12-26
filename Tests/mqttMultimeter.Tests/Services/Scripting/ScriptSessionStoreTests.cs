using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Tests.Services.Scripting;

[TestClass]
public sealed class ScriptSessionStoreTests
{
    [TestMethod]
    public void SetAndGet_StoresValuesAndReturnsDefaultForMissingKeys()
    {
        var store = new ScriptSessionStore();
        var changedCount = 0;
        store.Changed += (_, _) => changedCount++;

        Assert.AreEqual("fallback", store.Get("missing", "fallback"));
        Assert.IsFalse(store.Has("missing"));

        store.Set("device", new Dictionary<string, object?> { ["online"] = true, ["level"] = 42 });

        Assert.IsTrue(store.Has("device"));
        Assert.AreEqual(1, store.Count);
        Assert.AreEqual(1, changedCount);

        var stored = store.Get("device") as Dictionary<string, object?>;
        Assert.IsNotNull(stored);
        Assert.IsTrue((bool)stored["online"]!);
        Assert.AreEqual(42, stored["level"]);
    }

    [TestMethod]
    public void Increment_InitializesAndAccumulatesNumericCounters()
    {
        var store = new ScriptSessionStore();

        Assert.AreEqual(1d, store.Increment("seq"));
        Assert.AreEqual(2d, store.Increment("seq"));
        Assert.AreEqual(7d, store.Increment("seq", 5.0));
        Assert.AreEqual(7d, store.Get("seq"));
    }

    [TestMethod]
    public void RemoveAndClear_UpdatesKeysAndCount()
    {
        var store = new ScriptSessionStore();
        store.Set("b", 2);
        store.Set("a", 1);

        CollectionAssert.AreEqual(new[] { "a", "b" }, store.Keys());
        Assert.IsTrue(store.Remove("a"));
        Assert.IsFalse(store.Remove("a"));
        Assert.AreEqual(1, store.Count);

        store.Clear();
        Assert.AreEqual(0, store.Count);
        Assert.IsEmpty(store.Keys());
    }
}
