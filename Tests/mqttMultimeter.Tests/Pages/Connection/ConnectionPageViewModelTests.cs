using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Pages.Connection;

[TestClass]
public sealed class ConnectionPageViewModelTests
{
    static (ConnectionPageViewModel Page, FakeMqttClientService Mqtt) CreateSubject()
    {
        var mqtt = new FakeMqttClientService();
        var state = new InMemoryStateService();
        state.Set(ConnectionPageState.Key, new ConnectionPageState());
        var exportService = new ConnectionExportService(new JsonSerializerService());

        return (new ConnectionPageViewModel(mqtt, state, exportService), mqtt);
    }

    [TestMethod]
    public void AddItem_AppendsAndSelectsNewConnection()
    {
        var (page, _) = CreateSubject();

        page.AddItem();

        Assert.HasCount(1, page.Items.Collection);
        var item = page.Items.Collection[0];
        Assert.AreSame(item, page.Items.SelectedItem);
        Assert.AreEqual("Untitled", item.Name);
        Assert.AreEqual("localhost", item.ServerOptions.Host);
    }

    [TestMethod]
    public async Task ConnectAndDisconnect_UpdatesConnectionFlagsAndCallsMqttService()
    {
        var (page, mqtt) = CreateSubject();
        page.AddItem();
        var item = page.Items.SelectedItem!;

        await page.Connect(item);

        Assert.IsTrue(page.IsConnected);
        Assert.IsFalse(page.CanConnect);
        Assert.IsTrue(page.CanDisconnect);
        Assert.HasCount(1, mqtt.ConnectCalls);

        await page.Disconnect(item);

        Assert.IsFalse(page.IsConnected);
        Assert.IsTrue(page.CanConnect);
        Assert.AreEqual(1, mqtt.DisconnectCalls);
    }

    [TestMethod]
    public async Task ExportItemAndImport_AppendsImportedConnectionAndSelectsIt()
    {
        var (page, _) = CreateSubject();
        page.AddItem();
        page.Items.SelectedItem!.Name = "Shared Broker";
        page.Items.SelectedItem.ServerOptions.Host = "shared.example.org";

        using var stream = new MemoryStream();
        await page.ExportItemAsync(page.Items.SelectedItem, stream);

        stream.Position = 0;
        await page.ImportAsync(stream);

        Assert.HasCount(2, page.Items.Collection);
        Assert.AreSame(page.Items.Collection[1], page.Items.SelectedItem);
        Assert.AreEqual("Shared Broker", page.Items.SelectedItem!.Name);
        Assert.AreEqual("shared.example.org", page.Items.SelectedItem.ServerOptions.Host);
    }
}
