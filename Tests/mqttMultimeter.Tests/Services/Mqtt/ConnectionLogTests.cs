using System;
using System.Threading.Tasks;
using MQTTnet.Formatter;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.Mqtt;

/// <summary>
/// The log line for a lost connection.
/// </summary>
[TestClass]
public sealed class ConnectionLogTests
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [TestMethod]
    public async Task A_connection_which_closes_without_a_reason_says_so()
    {
        var warning = await LoseConnection(MqttProtocolVersion.V311, []);

        Assert.AreEqual("Lost the connection to the MQTT broker. The broker or the network closed the connection and gave no reason.", warning);
    }

    [TestMethod]
    public async Task A_reason_given_by_the_broker_is_logged()
    {
        // MQTT 5: a DISCONNECT with the reason "Administrative action".
        var warning = await LoseConnection(MqttProtocolVersion.V500, [0xE0, 0x02, 0x98, 0x00]);

        Assert.AreEqual("Lost the connection to the MQTT broker. Reason: AdministrativeAction", warning);
    }

    [TestMethod]
    public async Task A_broker_which_does_not_answer_a_ping_is_not_blamed_for_closing()
    {
        var warning = await LoseConnection(MqttProtocolVersion.V311, [], brokerCloses: false);

        Assert.StartsWith("Lost the connection to the MQTT broker because of an error: ", warning);
    }

    static async Task<string> LoseConnection(MqttProtocolVersion protocolVersion, byte[] lastPacket, bool brokerCloses = true)
    {
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (item, broker) = FakeBroker.Start(protocolVersion, async stream =>
        {
            await close.Task;
            await stream.WriteAsync(lastPacket);
        });

        if (!brokerCloses)
        {
            // The client pings after this many seconds and waits as long for the answer.
            item.SessionOptions.KeepAliveInterval = 1;
            item.ServerOptions.CommunicationTimeout = 1;
        }

        var logger = new WarningLogger();
        await using var dropReporter = new DropReporter(NullLogger<DropReporter>.Instance, TimeSpan.FromHours(1));
        var service = new MqttClientService(logger, dropReporter);

        await service.Connect(item).WaitAsync(Timeout);

        if (brokerCloses)
        {
            close.SetResult();
            await broker.WaitAsync(Timeout);
        }

        var warning = await logger.FirstWarning.WaitAsync(Timeout);
        close.TrySetResult();
        return warning;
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
