using System.Collections.Concurrent;
using MQTTnet;

namespace mqttMultimeter.Services.Scripting;

internal sealed class ScriptMessageWaiterRegistry
{
    readonly ConcurrentDictionary<Guid, PendingMessageWaiter> _waiters = new();

    public async Task<ScriptMqttMessage> WaitForMessageAsync(
        string topicFilter = "#",
        int timeoutMs = 10_000,
        Func<ScriptMqttMessage, bool>? predicate = null,
        CancellationToken cancellationToken = default)
    {
        if (timeoutMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMs), "Timeout must be greater than zero milliseconds.");
        }

        var normalizedFilter = string.IsNullOrWhiteSpace(topicFilter) ? "#" : topicFilter.Trim();
        var waiterId = Guid.NewGuid();
        var tcs = new TaskCompletionSource<ScriptMqttMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = new PendingMessageWaiter(normalizedFilter, predicate, tcs);

        _waiters[waiterId] = waiter;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);

            await using var registration = timeoutCts.Token.Register(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                }
                else
                {
                    tcs.TrySetException(new TimeoutException(
                        $"Timed out after {timeoutMs} ms waiting for an MQTT message matching '{normalizedFilter}'."));
                }
            });

            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            _waiters.TryRemove(waiterId, out _);
        }
    }

    public void NotifyMessageReceived(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        if (_waiters.IsEmpty)
        {
            return;
        }

        var message = ScriptMqttMessage.FromApplicationMessage(eventArgs.ApplicationMessage);
        foreach (var kvp in _waiters)
        {
            var waiter = kvp.Value;
            if (!ScriptTopicMatcher.IsMatch(message.Topic, waiter.TopicFilter))
            {
                continue;
            }

            if (waiter.Predicate is not null)
            {
                try
                {
                    if (!waiter.Predicate(message))
                    {
                        continue;
                    }
                }
                catch
                {
                    continue;
                }
            }

            waiter.CompletionSource.TrySetResult(message);
        }
    }

    sealed record PendingMessageWaiter(
        string TopicFilter,
        Func<ScriptMqttMessage, bool>? Predicate,
        TaskCompletionSource<ScriptMqttMessage> CompletionSource);
}
