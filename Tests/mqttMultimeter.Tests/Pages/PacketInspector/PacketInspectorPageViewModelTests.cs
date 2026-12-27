using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Diagnostics.PacketInspection;

namespace mqttMultimeter.Tests.Pages.PacketInspector;

[TestClass]
public sealed class PacketInspectorPageViewModelTests
{
    [TestMethod]
    public void StartStopRecording_TogglesPacketInspectionOnMqttService()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PacketInspectorPageViewModel(mqtt);

        page.StartStopRecording();
        Assert.IsTrue(page.IsRecordingEnabled);
        Assert.IsTrue(mqtt.IsInspectingPackets);

        page.StartStopRecording();
        Assert.IsFalse(page.IsRecordingEnabled);
        Assert.IsFalse(mqtt.IsInspectingPackets);
    }

    [TestMethod]
    public async Task PacketStream_DecodesControlPacketTypesAndDirection()
    {
        var mqtt = new FakeMqttClientService();
        var page = new PacketInspectorPageViewModel(mqtt);
        page.StartStopRecording();
        mqtt.ConnectPacketStream(bufferMs: 10, maxUiItems: 10);

        // 0x10 = CONNECT (1 << 4), 0x30 = PUBLISH (3 << 4)
        mqtt.EmitPacket(MqttPacketFlowDirection.Outbound, [0x10, 0x02, 0x00, 0x00]);
        mqtt.EmitPacket(MqttPacketFlowDirection.Inbound, [0x30, 0x02, 0x00, 0x01]);

        await Eventually.WaitUntilAsync(() => page.Packets.Count == 2);

        Assert.IsTrue(page.HasPackets);
        Assert.AreEqual(2, page.PacketCount);
        Assert.IsFalse(page.HasSelectedPacket);
        Assert.AreEqual("CONNECT (01)", page.Packets[0].Type);
        Assert.IsFalse(page.Packets[0].IsInbound);
        Assert.AreEqual("PUBLISH (03)", page.Packets[1].Type);
        Assert.IsTrue(page.Packets[1].IsInbound);

        page.SelectedPacket = page.Packets[1];
        Assert.IsTrue(page.HasSelectedPacket);
        CollectionAssert.AreEqual(page.Packets[1].Data, page.SelectedPacketData);

        page.ClearItems();
        Assert.IsEmpty(page.Packets);
        Assert.IsFalse(page.HasPackets);
        Assert.AreEqual(0, page.PacketCount);
        Assert.IsFalse(page.HasSelectedPacket);
        Assert.IsNull(page.SelectedPacket);
    }
}
