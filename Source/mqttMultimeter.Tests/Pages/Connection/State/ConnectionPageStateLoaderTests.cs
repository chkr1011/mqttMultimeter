using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Connection.State;

[TestClass]
public sealed class ConnectionPageStateLoaderTests
{
    static ConnectionPageViewModel CreateEmptyPage()
    {
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());

        return new ConnectionPageViewModel(
            new FakeMqttClientService(),
            state,
            new ConnectionExportService(new JsonSerializerService()));
    }

    [TestMethod]
    public void Apply_AddsDemoEntries_WhenStateIsNull()
    {
        var page = CreateEmptyPage();

        ConnectionPageStateLoader.Apply(page, null);

        Assert.HasCount(3, page.Items.Collection);
        Assert.AreEqual("localhost", page.Items.Collection[0].Name);
    }

    [TestMethod]
    public void Append_PreservesCustomClientIdAndRegeneratesGeneratedClientId()
    {
        var page = CreateEmptyPage();
        var oldGeneratedId = "mqttMultimeter-" + Guid.NewGuid();
        var state = new ConnectionPageState
        {
            Connections =
            [
                new ConnectionState { Name = "Custom", Host = "broker-a", ClientId = "my-custom-id" },
                new ConnectionState { Name = "Generated", Host = "broker-b", ClientId = oldGeneratedId }
            ]
        };

        var added = ConnectionPageStateLoader.Append(page, state);

        Assert.HasCount(2, added);
        Assert.AreEqual("my-custom-id", added[0].SessionOptions.ClientId);
        Assert.AreNotEqual(oldGeneratedId, added[1].SessionOptions.ClientId);
        Assert.IsTrue(SessionOptionsViewModel.IsGeneratedClientId(added[1].SessionOptions.ClientId));
    }

    [TestMethod]
    public void Append_ClampsMaxUiItemsToValidBounds()
    {
        var page = CreateEmptyPage();
        var state = new ConnectionPageState
        {
            Connections =
            [
                new ConnectionState { Name = "TooLow", MaxUiItems = 1 },
                new ConnectionState { Name = "TooHigh", MaxUiItems = 999_999 }
            ]
        };

        var added = ConnectionPageStateLoader.Append(page, state);

        Assert.AreEqual(MessageProcessingOptionsViewModel.MinMaxUiItems, added[0].MessageProcessingOptions.MaxUiItems);
        Assert.AreEqual(MessageProcessingOptionsViewModel.MaxMaxUiItems, added[1].MessageProcessingOptions.MaxUiItems);
    }
}
