using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class UserPropertiesViewModelTests
{
    [TestMethod]
    public void AddAndRemoveItems_UpdatesCollection()
    {
        var viewModel = new UserPropertiesViewModel();

        viewModel.AddItem("env", "prod");
        viewModel.AddEmptyItem();

        Assert.HasCount(2, viewModel.Items);
        Assert.AreEqual("env", viewModel.Items[0].Name);
        Assert.AreEqual("prod", viewModel.Items[0].Value);
        Assert.AreEqual(string.Empty, viewModel.Items[1].Name);

        viewModel.RemoveItem(viewModel.Items[0]);

        Assert.HasCount(1, viewModel.Items);
        Assert.AreEqual(string.Empty, viewModel.Items[0].Name);
    }

    [TestMethod]
    public void Load_ReplacesExistingItemsWithMqttUserProperties()
    {
        var viewModel = new UserPropertiesViewModel();
        viewModel.AddItem("old", "value");

        viewModel.Load([new MqttUserProperty("trace-id", Encoding.UTF8.GetBytes("abc-123"))]);

        Assert.HasCount(1, viewModel.Items);
        Assert.AreEqual("trace-id", viewModel.Items[0].Name);
        Assert.AreEqual("abc-123", viewModel.Items[0].Value);
    }

    [TestMethod]
    public void Load_WithNull_ClearsCollection()
    {
        var viewModel = new UserPropertiesViewModel();
        viewModel.AddItem("key", "value");

        viewModel.Load(null);

        Assert.IsEmpty(viewModel.Items);
    }
}
