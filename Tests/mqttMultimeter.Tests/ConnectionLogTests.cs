using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using mqttMultimeter.Logging;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Formatter;
using Xunit;

namespace mqttMultimeter.Tests;

/// <summary>
/// The log line for a lost connection, with a socket which answers like a broker and then closes.
/// </summary>
public sealed class ConnectionLogTests
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_connection_which_closes_without_a_reason_says_so()
    {
        var warning = await LoseConnection(MqttProtocolVersion.V311, [0x20, 0x02, 0x00, 0x00], []);

        Assert.Equal("Lost the connection to the MQTT broker. The broker or the network closed the connection and gave no reason.", warning);
    }

    [Fact]
    public async Task A_reason_given_by_the_broker_is_logged()
    {
        // MQTT 5: a DISCONNECT with the reason "Administrative action".
        var warning = await LoseConnection(MqttProtocolVersion.V500, [0x20, 0x03, 0x00, 0x00, 0x00], [0xE0, 0x02, 0x98, 0x00]);

        Assert.Equal("Lost the connection to the MQTT broker. Reason: AdministrativeAction", warning);
    }

    static async Task<string> LoseConnection(MqttProtocolVersion protocolVersion, byte[] connectAcknowledgement, byte[] lastPacket)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();

            Assert.NotEqual(0, await stream.ReadAsync(new byte[4096]));
            await stream.WriteAsync(connectAcknowledgement);
            await close.Task;
            await stream.WriteAsync(lastPacket);
        });

        var logger = new WarningLogger();
        await using var dropReporter = new DropReporter(NullLogger<DropReporter>.Instance, TimeSpan.FromHours(1));
        var service = new MqttClientService(logger, dropReporter);

        // The item only keeps its page, and a real one needs a running UI.
        var item = new ConnectionItemViewModel((ConnectionPageViewModel)RuntimeHelpers.GetUninitializedObject(typeof(ConnectionPageViewModel)));
        item.ServerOptions.Host = IPAddress.Loopback.ToString();
        item.ServerOptions.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        item.ServerOptions.SelectedProtocolVersion = item.ServerOptions.ProtocolVersions.Single(version => version.Value == protocolVersion);

        await service.Connect(item).WaitAsync(Timeout);

        close.SetResult();
        await broker.WaitAsync(Timeout);

        return await logger.FirstWarning.WaitAsync(Timeout);
    }

    sealed class WarningLogger : ILogger<MqttClientService>
    {
        readonly TaskCompletionSource<string> _firstWarning = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> FirstWarning => _firstWarning.Task;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                _firstWarning.TrySetResult(formatter(state, exception));
            }
        }
    }
}
