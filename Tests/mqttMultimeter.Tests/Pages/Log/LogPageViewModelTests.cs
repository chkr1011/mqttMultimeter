using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Diagnostics.Logger;

namespace mqttMultimeter.Tests.Pages.Log;

[TestClass]
public sealed class LogPageViewModelTests
{
    [TestMethod]
    public async Task LogStream_RecordsEntriesOnlyWhenRecordingIsEnabled()
    {
        var mqtt = new FakeMqttClientService();
        using var log = new TemporaryApplicationLog();
        var page = new LogPageViewModel(mqtt, log.Log);
        page.SelectedSource = page.Sources.Single(source => source.Value == LogSource.MqttClient);
        mqtt.ConnectLogStream(bufferMs: 10, maxUiItems: 10);

        mqtt.EmitLog(MqttNetLogLevel.Info, "Client", "ignored while paused");
        await Task.Delay(40);
        Assert.IsEmpty(page.Items);

        page.StartStopRecording();
        mqtt.EmitLog(MqttNetLogLevel.Warning, "Client", "recorded warning");

        await Eventually.WaitUntilAsync(() => page.Items.Count == 1);

        Assert.HasCount(1, page.Items);
        var entry = page.Items[0];
        Assert.IsTrue(entry.IsWarning);
        Assert.AreEqual("Client", entry.Source);
        Assert.AreEqual("recorded warning", entry.Message);
    }

    [TestMethod]
    public async Task ClearItems_RemovesAllRecordedLogEntries()
    {
        var mqtt = new FakeMqttClientService();
        using var log = new TemporaryApplicationLog();
        var page = new LogPageViewModel(mqtt, log.Log);
        page.SelectedSource = page.Sources.Single(source => source.Value == LogSource.MqttClient);
        page.StartStopRecording();
        mqtt.ConnectLogStream(bufferMs: 10, maxUiItems: 10);

        mqtt.EmitLog(MqttNetLogLevel.Error, "Broker", "failure");
        await Eventually.WaitUntilAsync(() => page.Items.Count == 1);

        Assert.IsTrue(page.HasItems);
        Assert.AreEqual(1, page.ItemCount);

        page.ClearItems();

        Assert.IsEmpty(page.Items);
        Assert.IsFalse(page.HasItems);
        Assert.AreEqual(0, page.ItemCount);
    }
}
