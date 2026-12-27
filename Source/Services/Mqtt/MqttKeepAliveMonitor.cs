using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Exceptions;

namespace mqttMultimeter.Services.Mqtt;

internal static class MqttKeepAliveMonitor
{
    /// <summary>
    /// Sends pings while the broker keeps sending packets, even when it does not answer them.
    /// MQTTnet closes the connection when one of its own pings is not answered within half of the
    /// keep-alive period, but a busy broker can be that late while messages still arrive.
    /// When nothing arrives anymore this loop stops sending so MQTTnet's built-in keep-alive
    /// takes over and detects the dead connection.
    /// </summary>
    public static async Task RunAsync(
        IMqttClient client,
        TimeSpan keepAlive,
        Func<long> readReceivedPacketsCount,
        ILogger<MqttClientService> logger,
        CancellationToken cancellationToken)
    {
        var interval = keepAlive / 4;
        var receivedAtLastPing = -1L;

        try
        {
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false) && client.IsConnected)
            {
                var received = readReceivedPacketsCount();
                if (received == receivedAtLastPing)
                {
                    continue;
                }

                receivedAtLastPing = received;

                // Waits for at most one interval, so a late answer does not delay the next ping.
                await SendPingAsync(client, interval, logger, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on disconnect.
        }
        catch (Exception exception)
        {
            // An error here must not block the next connect or disconnect. The MQTTnet keep-alive takes over.
            logger.LogPingFailed(exception);
        }
    }

    static async Task SendPingAsync(
        IMqttClient client,
        TimeSpan answerTimeout,
        ILogger<MqttClientService> logger,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(answerTimeout);

        try
        {
            await client.PingAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested || !client.IsConnected)
        {
            // Expected when the connection ends.
        }
        catch (Exception exception) when (exception is OperationCanceledException or MqttCommunicationTimedOutException)
        {
            logger.LogPingNotAnswered();
        }
        catch (Exception exception)
        {
            logger.LogPingFailed(exception);
        }
    }
}
