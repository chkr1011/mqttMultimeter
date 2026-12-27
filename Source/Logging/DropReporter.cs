using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Logging;

/// <summary>
/// Counts dropped messages, dropped packet inspections and messages skipped by the auto-responder,
/// and logs one line per kind and interval.
/// A flood must not turn into one log entry per drop, so counting is a single atomic increment.
/// </summary>
public sealed class DropReporter : IAsyncDisposable
{
    static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(100);

    readonly ILogger<DropReporter> _logger;
    readonly TimeSpan _interval;

    Timer? _timer;
    long _droppedMessagesCount;
    long _droppedPacketsCount;
    long _skippedAutoResponderMessagesCount;

    public DropReporter(ILogger<DropReporter> logger, TimeSpan interval)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
        _interval = interval < MinimumInterval ? MinimumInterval : interval;
    }

    public void CountDroppedMessage()
    {
        Interlocked.Increment(ref _droppedMessagesCount);
    }

    public void CountDroppedPacket()
    {
        Interlocked.Increment(ref _droppedPacketsCount);
    }

    public void CountSkippedAutoResponderMessage()
    {
        Interlocked.Increment(ref _skippedAutoResponderMessagesCount);
    }

    /// <summary>
    /// Logs the drops counted since the last call. Kinds without drops are not logged.
    /// </summary>
    public void Flush()
    {
        var droppedMessagesCount = Interlocked.Exchange(ref _droppedMessagesCount, 0);
        if (droppedMessagesCount > 0)
        {
            _logger.LogReceivedMessagesDropped(droppedMessagesCount);
        }

        var droppedPacketsCount = Interlocked.Exchange(ref _droppedPacketsCount, 0);
        if (droppedPacketsCount > 0)
        {
            _logger.LogPacketInspectionsDropped(droppedPacketsCount);
        }

        var skippedAutoResponderMessagesCount = Interlocked.Exchange(ref _skippedAutoResponderMessagesCount, 0);
        if (skippedAutoResponderMessagesCount > 0)
        {
            _logger.LogAutoResponderMessagesSkipped(skippedAutoResponderMessagesCount);
        }
    }

    public void Start()
    {
        _timer ??= new Timer(_ => Flush(), null, _interval, _interval);
    }

    /// <summary>
    /// Stops the interval and logs the drops which are not reported yet.
    /// </summary>
    public async Task StopAsync()
    {
        var timer = Interlocked.Exchange(ref _timer, null);
        if (timer != null)
        {
            // Completes only after a running callback has finished.
            await timer.DisposeAsync().ConfigureAwait(false);
        }

        Flush();
    }

    public ValueTask DisposeAsync()
    {
        return new ValueTask(StopAsync());
    }
}

internal static partial class DropReporterExtensions
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Warning, Message = "Dropped {Count} received messages because the message channel was full.")]
    public static partial void LogReceivedMessagesDropped(this ILogger<DropReporter> logger, long count);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Dropped {Count} packet inspections because the packet inspection channel was full.")]
    public static partial void LogPacketInspectionsDropped(this ILogger<DropReporter> logger, long count);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Skipped {Count} messages for the auto-responder scripts because their rate limit was reached.")]
    public static partial void LogAutoResponderMessagesSkipped(this ILogger<DropReporter> logger, long count);
}
