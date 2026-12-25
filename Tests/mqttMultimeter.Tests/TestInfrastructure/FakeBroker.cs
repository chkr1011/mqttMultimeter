using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using MQTTnet.Formatter;

namespace mqttMultimeter.Tests.TestInfrastructure;

/// <summary>
/// A socket which answers one connect like a broker does, without a broker.
/// </summary>
public static class FakeBroker
{
    /// <summary>
    /// Returns what to connect to the broker with, and the task of the broker. Once the client is connected,
    /// the broker runs <paramref name="session"/> and then closes the connection.
    /// </summary>
    public static (ConnectionItemViewModel Item, Task Session) Start(MqttProtocolVersion protocolVersion, Func<NetworkStream, Task> session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        // The item only keeps its page, and a real one needs a running UI.
        var item = new ConnectionItemViewModel((ConnectionPageViewModel)RuntimeHelpers.GetUninitializedObject(typeof(ConnectionPageViewModel)));
        item.ServerOptions.Host = IPAddress.Loopback.ToString();
        item.ServerOptions.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        item.ServerOptions.SelectedProtocolVersion = item.ServerOptions.ProtocolVersions.Single(version => version.Value == protocolVersion);

        // A CONNACK which accepts. MQTT 5 has one more byte for its properties.
        byte[] acknowledgement = protocolVersion == MqttProtocolVersion.V500 ? [0x20, 0x03, 0x00, 0x00, 0x00] : [0x20, 0x02, 0x00, 0x00];

        var task = Task.Run(async () =>
        {
            using (listener)
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();

                Assert.AreNotEqual(0, await stream.ReadAsync(new byte[4096]));
                await stream.WriteAsync(acknowledgement);
                await session(stream);
            }
        });

        return (item, task);
    }
}
