using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Subscriptions;

[TestClass]
public sealed class SubscriptionColorPaletteTests
{
    [TestMethod]
    public void TryNormalizeHexColor_HandlesValidAndInvalidInputs()
    {
        Assert.IsTrue(SubscriptionColorPalette.TryNormalizeHexColor(null, out var empty));
        Assert.IsNull(empty);

        Assert.IsTrue(SubscriptionColorPalette.TryNormalizeHexColor("#abc", out var shortHex));
        Assert.AreEqual("#AABBCC", shortHex);

        Assert.IsTrue(SubscriptionColorPalette.TryNormalizeHexColor("2563eb", out var sixHex));
        Assert.AreEqual("#2563EB", sixHex);

        Assert.IsTrue(SubscriptionColorPalette.TryNormalizeHexColor("#802563eb", out var eightHex));
        Assert.AreEqual("#802563EB", eightHex);

        Assert.IsFalse(SubscriptionColorPalette.TryNormalizeHexColor("#12345", out var badLen));
        Assert.IsNull(badLen);

        Assert.IsFalse(SubscriptionColorPalette.TryNormalizeHexColor("#GGGGGG", out var badChars));
        Assert.IsNull(badChars);
    }

    [TestMethod]
    public void MatchColorTag_PrefersMostSpecificTopicFilter()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        var page = new SubscriptionsPageViewModel(mqtt, state);

        page.AddItem();
        page.Items.Collection[0].Name = "All";
        page.Items.Collection[0].Topic = "sensors/#";
        page.Items.Collection[0].SelectColorTag("#2563EB");

        page.AddItem();
        page.Items.Collection[1].Name = "Single Wildcard";
        page.Items.Collection[1].Topic = "sensors/+/temp";
        page.Items.Collection[1].SelectColorTag("#10B981");

        page.AddItem();
        page.Items.Collection[2].Name = "Exact Room1";
        page.Items.Collection[2].Topic = "sensors/room1/temp";
        page.Items.Collection[2].SelectColorTag("#F43F5E");

        var rules = page.GetColorTagRules();

        Assert.AreEqual("#F43F5E", SubscriptionColorPalette.MatchColorTag("sensors/room1/temp", rules)?.ColorHex);
        Assert.AreEqual("#10B981", SubscriptionColorPalette.MatchColorTag("sensors/room2/temp", rules)?.ColorHex);
        Assert.AreEqual("#2563EB", SubscriptionColorPalette.MatchColorTag("sensors/room2/humidity", rules)?.ColorHex);
        Assert.IsNull(SubscriptionColorPalette.MatchColorTag("other/topic", rules));
    }

    [TestMethod]
    public void SubscriptionItem_CustomColorHexValidatesAndRaisesTagsChanged()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(SubscriptionsPageState.Key, new SubscriptionsPageState());
        var page = new SubscriptionsPageViewModel(mqtt, state);

        var notifications = 0;
        page.SubscriptionTagsChanged += (_, _) => notifications++;

        page.AddItem();
        var item = page.Items.Collection[0];
        item.Topic = "devices/#";
        item.CustomColorHex = "not-a-color";

        Assert.IsTrue(item.HasInvalidCustomColor);
        Assert.IsFalse(item.HasColorTag);

        item.CustomColorHex = "#14b8a6";
        Assert.IsFalse(item.HasInvalidCustomColor);
        Assert.IsTrue(item.HasColorTag);
        Assert.AreEqual("#14B8A6", item.ColorTag);
        Assert.IsGreaterThanOrEqualTo(2, notifications);

        item.ClearColorTag();
        Assert.IsFalse(item.HasColorTag);
        Assert.AreEqual(string.Empty, item.CustomColorHex);
    }

    [TestMethod]
    public void GetBrush_ReturnsCachedImmutableBrushForValidHexAndNullForInvalid()
    {
        var brush1 = SubscriptionColorPalette.GetBrush("#2563eb");
        var brush2 = SubscriptionColorPalette.GetBrush("#2563EB");

        Assert.IsNotNull(brush1);
        Assert.AreSame(brush1, brush2);
        Assert.IsNull(SubscriptionColorPalette.GetBrush(null));
        Assert.IsNull(SubscriptionColorPalette.GetBrush("invalid"));
    }
}
