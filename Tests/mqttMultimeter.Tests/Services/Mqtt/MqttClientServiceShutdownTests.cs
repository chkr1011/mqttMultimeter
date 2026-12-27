using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet.Formatter;

namespace mqttMultimeter.Tests.Services.Mqtt;

[TestClass]
public sealed class MqttClientServiceShutdownTests
{
    const byte DisconnectPacketType = 0xE0;

    // More than fit into the message channel of the service.
    const int MessagesToFillTheChannel = 60_000;

    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    [TestMethod]
    public async Task ClosingTheContainer_SendsDisconnect()
    {
        var (item, broker) = FakeBroker.Start(MqttProtocolVersion.V311, WaitForDisconnectPacket);

        var services = new ServiceCollection()
            .AddSingleton<ILogger<MqttClientService>>(NullLogger<MqttClientService>.Instance)
            .AddSingleton<IMqttClientService, MqttClientService>()
            .BuildServiceProvider();

        await services.GetRequiredService<IMqttClientService>().Connect(item).WaitAsync(Timeout);
        await services.DisposeAsync().AsTask().WaitAsync(Timeout);

        await broker.WaitAsync(Timeout);
    }

    [TestMethod]
    public async Task ClosingTheContainer_WithoutConnection_DoesNotThrow()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILogger<MqttClientService>>(NullLogger<MqttClientService>.Instance)
            .AddSingleton<IMqttClientService, MqttClientService>()
            .BuildServiceProvider();

        Assert.IsFalse(services.GetRequiredService<IMqttClientService>().IsConnected);

        await services.DisposeAsync().AsTask().WaitAsync(Timeout);
    }

    [TestMethod]
    public async Task Disconnect_AfterMessageProcessingFailedAndTheChannelIsFull_Completes()
    {
        var (item, broker) = FakeBroker.Start(MqttProtocolVersion.V311, async stream =>
        {
            // PUBLISH with QoS 0, topic "a" and no payload.
            byte[] message = [0x30, 0x03, 0x00, 0x01, 0x61];
            await stream.WriteAsync(Enumerable.Repeat(message, MessagesToFillTheChannel).SelectMany(bytes => bytes).ToArray());
            await WaitForDisconnectPacket(stream);
        });
        item.MessageProcessingOptions.DropMessagesOnOverload = false;

        var service = new MqttClientService(NullLogger<MqttClientService>.Instance);
        service.MessageStreamConnected += args => args.Stream.Subscribe(_ => throw new InvalidOperationException("Subscriber failed."));

        await service.Connect(item).WaitAsync(Timeout);

        // Nothing empties the channel anymore, so the client reads on until its message handler waits for space.
        var received = -1L;
        while (received != service.ReceivedMessagesCount || received == 0)
        {
            received = service.ReceivedMessagesCount;
            await Task.Delay(200);
        }

        Assert.IsLessThan(MessagesToFillTheChannel, received);

        await service.Disconnect().WaitAsync(Timeout);
        await broker.WaitAsync(Timeout);
    }

    static async Task WaitForDisconnectPacket(NetworkStream stream)
    {
        // The client only sends packets of two bytes here: pings and the disconnect.
        var packet = new byte[2];
        do
        {
            await stream.ReadExactlyAsync(packet);
        }
        while (packet[0] != DisconnectPacketType);
    }
}
