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

    readonly string _path = Path.Combine(folder, FileName);
    readonly Lock _syncRoot = new();

    // Also set by the worker thread. It must not take the lock, because closing waits for that thread.
    volatile string? _failure;
    Logger? _file;

    /// <summary>
    /// Why entries did not reach the file, or null. Applying the settings again opens the file anew.
    /// </summary>
    public string? Failure => _failure;

    public void Apply(LoggingSettings settings)
    {
        lock (_syncRoot)
        {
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
        lock (_syncRoot)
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
        // Writes the waiting entries first.
        _file?.Dispose();
        _file = null;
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

        _file = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            // A full queue drops the entry and tells the listener. Waiting would block the app because of its log.
            .WriteTo.Fallible(sinks => sinks.Async(queue => queue.Logger(file, attemptDispose: true)), this)
            .CreateLogger();
    }

    void ILoggingFailureListener.OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
    {
        // A temporary failure is retried by the sink. The first other one says the most about the cause.
        if (kind != LoggingFailureKind.Temporary)
        {
            _failure ??= exception?.Message ?? message;
        }
    }
}
