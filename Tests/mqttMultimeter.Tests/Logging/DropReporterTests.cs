using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Logging;

namespace mqttMultimeter.Tests.Logging;

[TestClass]
public sealed class DropReporterTests
{
    static readonly TimeSpan NoTick = TimeSpan.FromHours(1);

    [TestMethod]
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

        var entry = Assert.ContainsSingle(logger.Entries);
        Assert.AreEqual(LogLevel.Warning, entry.Level);
        Assert.AreEqual(10_000L, entry.Count);
    }

    [TestMethod]
    public void Flush_without_drops_logs_nothing()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Flush();

        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void Flush_logs_messages_and_packets_apart()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.CountDroppedMessage();
        reporter.CountDroppedPacket();
        reporter.CountDroppedPacket();
        reporter.Flush();

        Assert.HasCount(2, logger.Entries);
        Assert.Contains("messages", logger.Entries[0].Message);
        Assert.AreEqual(1L, logger.Entries[0].Count);
        Assert.Contains("packet", logger.Entries[1].Message);
        Assert.AreEqual(2L, logger.Entries[1].Count);
    }

    [TestMethod]
    public async Task Start_reports_the_drops_without_a_flush_call()
    {
        var logger = new RecordingLogger();
        await using var reporter = new DropReporter(logger, TimeSpan.FromMilliseconds(20));

        reporter.Start();
        reporter.CountDroppedMessage();

        await logger.FirstEntry.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.AreEqual(1L, Assert.ContainsSingle(logger.Entries).Count);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-5_000)]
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

            Assert.HasCount(expected, logger.Entries);
        }
    }

    [TestMethod]
    public async Task StopAsync_reports_what_is_left()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Start();
        reporter.CountDroppedPacket();
        await reporter.StopAsync();

        Assert.AreEqual(1L, Assert.ContainsSingle(logger.Entries).Count);
    }

    [TestMethod]
    public async Task DisposeAsync_twice_reports_the_rest_once()
    {
        var logger = new RecordingLogger();
        var reporter = new DropReporter(logger, NoTick);

        reporter.Start();
        reporter.CountDroppedMessage();
        await reporter.DisposeAsync();
        await reporter.DisposeAsync();

        Assert.ContainsSingle(logger.Entries);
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
