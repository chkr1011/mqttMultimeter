using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace mqttMultimeter.Logging;

/// <summary>
/// Writes the log into rolling files in one folder. A worker thread does this, so logging does not wait for the disk.
/// </summary>
public sealed class FileDestination(string folder) : ILogEventSink, ILoggingFailureListener, IDisposable
{
    const string FileName = "mqttMultimeter.log";
    const string OutputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    // Held while a file is opened or closed, which waits for the disk.
    readonly Lock _applyLock = new();
    readonly string _path = Path.Combine(folder, FileName);
    // Never held while waiting for the disk, because every log call takes it.
    readonly Lock _syncRoot = new();

    // Also set by the worker thread. It must not take a lock, because closing waits for that thread.
    volatile string? _failure;
    Logger? _file;
    volatile bool _hasDroppedEntries;

    /// <summary>
    /// Why entries did not reach the file, or null. Applying the settings again opens the file anew.
    /// </summary>
    public string? Failure => _failure;

    /// <summary>
    /// True when entries came faster than the disk could take them. Applying the settings again resets it.
    /// </summary>
    public bool HasDroppedEntries => _hasDroppedEntries;

    public void Apply(LoggingSettings settings)
    {
        lock (_applyLock)
        {
            _hasDroppedEntries = false;

            if (!settings.FileEnabled)
            {
                Close();
            }
            else if (_file == null || _failure != null)
            {
                Close();
                Open(settings);
            }
        }
    }

    public void Dispose()
    {
        lock (_applyLock)
        {
            Close();
        }
    }

    public void Emit(LogEvent logEvent)
    {
        lock (_syncRoot)
        {
            _file?.Write(logEvent);
        }
    }

    void Close()
    {
        Logger? file;
        lock (_syncRoot)
        {
            file = _file;
            _file = null;
        }

        // Writes the waiting entries first.
        file?.Dispose();
        _failure = null;
    }

    void Open(LoggingSettings settings)
    {
        var file = new LoggerConfiguration()
            // The level is already decided by the logger which feeds this destination.
            .MinimumLevel.Verbose()
            // The file sink does not throw, it only tells a failure listener.
            .WriteTo.Fallible(sinks => sinks.File(_path,
                    outputTemplate: OutputTemplate,
                    formatProvider: CultureInfo.InvariantCulture,
                    // Two instances of the app write into the same file.
                    shared: true,
                    fileSizeLimitBytes: Math.Max(settings.FileSizeLimitBytes, 1),
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: Math.Max(settings.RetainedFiles, 1)),
                this)
            .CreateLogger();

        // The sink opens the file at its first entry. This one is not queued, so a failure shows right away.
        file.ForContext<FileDestination>().Information("The log file is open");

        var queuedFile = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            // A full queue drops the entry and tells the listener. Waiting would block the app because of its log.
            .WriteTo.Fallible(sinks => sinks.Async(queue => queue.Logger(file, attemptDispose: true)), new QueueListener(this))
            .CreateLogger();

        lock (_syncRoot)
        {
            _file = queuedFile;
        }
    }

    void ILoggingFailureListener.OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
    {
        // A temporary failure is retried by the sink. The first other one says the most about the cause.
        if (kind != LoggingFailureKind.Temporary)
        {
            _failure ??= exception?.Message ?? message;
        }
    }

    sealed class QueueListener(FileDestination destination) : ILoggingFailureListener
    {
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
        {
            // The queue only fails when it is full. The file reports its own failures.
            destination._hasDroppedEntries = true;
        }
    }
}
