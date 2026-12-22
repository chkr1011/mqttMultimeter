using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using Xunit;

namespace mqttMultimeter.Tests;

public sealed class DropReporterTests
{
    static readonly TimeSpan NoTick = TimeSpan.FromHours(1);

    [Fact]
    public void Flush_logs_one_entry_with_the_drops_of_all_threads()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        var threads = Enumerable.Range(0, 4)
            .Select(_ => new Thread(() =>
            {
                for (var i = 0; i < 2_500; i++)
                {
                    reporter.CountDroppedMessage();
                }
            }))
            .ToList();

        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        reporter.Flush();
        reporter.Flush();

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(10_000L, entry.Count);
    }

    [Fact]
    public void Flush_without_drops_logs_nothing()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Flush();

        Assert.Empty(logger.Entries);
    }

    [Fact]
    public void Flush_logs_messages_and_packets_apart()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.CountDroppedMessage();
        reporter.CountDroppedPacket();
        reporter.CountDroppedPacket();
        reporter.Flush();

        Assert.Collection(logger.Entries,
            e =>
            {
                Assert.Contains("messages", e.Message);
                Assert.Equal(1L, e.Count);
            },
            e =>
            {
                Assert.Contains("packet", e.Message);
                Assert.Equal(2L, e.Count);
            });
    }

    [Fact]
    public async Task Start_reports_the_drops_without_a_flush_call()
    {
        var logger = new RecordingLogger();
        await using var reporter = new DropReporter(logger, TimeSpan.FromMilliseconds(20));

        reporter.Start();
        reporter.CountDroppedMessage();

        await logger.FirstEntry.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1L, Assert.Single(logger.Entries).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5_000)]
    public async Task Start_keeps_reporting_when_the_interval_is_too_small(int interval)
    {
        var logger = new RecordingLogger();
        await using var reporter = new DropReporter(logger, TimeSpan.FromMilliseconds(interval));

        reporter.Start();

        for (var expected = 1; expected <= 2; expected++)
        {
            // A moment without drops, so a timer which only fires once is over.
            await Task.Delay(TimeSpan.FromMilliseconds(300));
            reporter.CountDroppedMessage();

            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (logger.Entries.Count < expected && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            Assert.Equal(expected, logger.Entries.Count);
        }
    }

    [Fact]
    public async Task StopAsync_reports_what_is_left()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Start();
        reporter.CountDroppedPacket();
        await reporter.StopAsync();

        Assert.Equal(1L, Assert.Single(logger.Entries).Count);
    }

    [Fact]
    public async Task DisposeAsync_twice_reports_the_rest_once()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Start();
        reporter.CountDroppedMessage();
        await reporter.DisposeAsync();
        await reporter.DisposeAsync();

        Assert.Single(logger.Entries);
    }

    sealed record Entry(LogLevel Level, string Message, object? Count);

    sealed class RecordingLogger : ILogger<DropReporter>
    {
        readonly ConcurrentQueue<Entry> _entries = new();
        readonly TaskCompletionSource _firstEntry = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<Entry> Entries => _entries.ToArray();

        public Task FirstEntry => _firstEntry.Task;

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
            var values = (IReadOnlyList<KeyValuePair<string, object?>>)state!;
            _entries.Enqueue(new Entry(logLevel, formatter(state, exception), values.Single(v => v.Key == "Count").Value));
            _firstEntry.TrySetResult();
        }
    }
}
