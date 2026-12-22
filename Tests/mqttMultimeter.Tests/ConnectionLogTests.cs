using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Formatter;
using Xunit;

namespace mqttMultimeter.Tests;

/// <summary>
/// The log line for a lost connection.
/// </summary>
public sealed class ConnectionLogTests
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_connection_which_closes_without_a_reason_says_so()
    {
        var warning = await LoseConnection(MqttProtocolVersion.V311, []);

        Assert.Equal("Lost the connection to the MQTT broker. The broker or the network closed the connection and gave no reason.", warning);
    }

    [Fact]
    public async Task A_reason_given_by_the_broker_is_logged()
    {
        // MQTT 5: a DISCONNECT with the reason "Administrative action".
        var warning = await LoseConnection(MqttProtocolVersion.V500, [0xE0, 0x02, 0x98, 0x00]);

        Assert.Equal("Lost the connection to the MQTT broker. Reason: AdministrativeAction", warning);
    }

    static async Task<string> LoseConnection(MqttProtocolVersion protocolVersion, byte[] lastPacket)
    {
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (item, broker) = FakeBroker.Start(protocolVersion, lastPacket, close.Task);

        var logger = new WarningLogger();
        await using var dropReporter = new DropReporter(NullLogger<DropReporter>.Instance, TimeSpan.FromHours(1));
        var service = new MqttClientService(logger, dropReporter);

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
