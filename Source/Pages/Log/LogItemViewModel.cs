using System;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;

namespace mqttMultimeter.Pages.Log;

/// <summary>
/// One row of the log page. <paramref name="level"/> is the level with the name its source gives it.
/// </summary>
public sealed class LogItemViewModel(ApplicationLogEntry entry, string level)
{
    public ApplicationLogEntry Entry { get; } = entry;

    public string? Exception => Entry.Exception;

    public bool IsError => Entry.Level >= LogLevel.Error;

    public bool IsInformation => Entry.Level == LogLevel.Information;

    public bool IsVerbose => Entry.Level <= LogLevel.Debug;

    public bool IsWarning => Entry.Level == LogLevel.Warning;

    public string Level { get; } = level;

    public string Message => Entry.Message;

    public string Source => Entry.Source;

    public DateTimeOffset Timestamp => Entry.Timestamp;
}