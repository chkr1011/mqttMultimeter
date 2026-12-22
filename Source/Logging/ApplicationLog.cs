using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Display;

namespace mqttMultimeter.Logging;

/// <summary>
/// The log of the app. Its logger is built once, so every <see cref="ILogger"/> stays valid
/// when the settings change.
/// </summary>
public sealed class ApplicationLog : IDisposable
{
    readonly FileDestination _fileDestination;
    readonly LoggingLevelSwitch _levelSwitch = new();
    readonly Logger _logger;

    public ApplicationLog(LoggingSettings settings, string folder)
    {
        var entries = new ReplaySubject<ApplicationLogEntry>(Math.Max(settings.PageEntries, 1));
        Entries = entries.AsObservable();
        Folder = folder;
        _fileDestination = new FileDestination(folder);

        _logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(_levelSwitch)
            .WriteTo.Sink(new EntrySink(Subject.Synchronize(entries)))
            .WriteTo.Sink(_fileDestination)
            .CreateLogger();

        // Not SerilogLoggerFactory: it ignores the providers added later, for example by the developer tools.
        LoggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(builder =>
        {
            // The default of this factory is Information. The level of the settings decides, not this one.
            builder.SetMinimumLevel(LogLevel.Debug);
#if DEBUG
            builder.AddDebug();
#endif
            builder.AddSerilog(_logger);
        });

        Apply(settings);
    }

    public IObservable<ApplicationLogEntry> Entries { get; }

    public string? FileFailure => _fileDestination.Failure;

    public bool HasDroppedFileEntries => _fileDestination.HasDroppedEntries;

    /// <summary>
    /// Where the log files are.
    /// </summary>
    public string Folder { get; }

    public ILoggerFactory LoggerFactory { get; }

    /// <summary>
    /// The settings applied last.
    /// </summary>
    public LoggingSettings Settings { get; private set; }

    [MemberNotNull(nameof(Settings))]
    public void Apply(LoggingSettings settings)
    {
        Settings = settings;
        _levelSwitch.MinimumLevel = LevelConvert.ToSerilogLevel(settings.MinimumLevel);
        _fileDestination.Apply(settings);
    }

    public void Dispose()
    {
        LoggerFactory.Dispose();
        _logger.Dispose();
    }

    sealed class EntrySink(IObserver<ApplicationLogEntry> entries) : ILogEventSink
    {
        readonly MessageTemplateTextFormatter _messageFormatter = new("{Message:lj}", CultureInfo.InvariantCulture);

        public void Emit(LogEvent logEvent)
        {
            var message = new StringWriter();
            _messageFormatter.Format(logEvent, message);

            var source = logEvent.Properties.TryGetValue(Constants.SourceContextPropertyName, out var value) && value is ScalarValue { Value: string name }
                ? name
                : string.Empty;

            entries.OnNext(new ApplicationLogEntry(logEvent.Timestamp, LevelConvert.ToExtensionsLevel(logEvent.Level), source, message.ToString(), logEvent.Exception?.ToString()));
        }
    }
}
