using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Logging;

/// <summary>
/// The log settings and the only place for their defaults. Numbers are floored where they are used.
/// </summary>
public sealed record LoggingSettings
{
    public const string StateKey = "Logging";

    [JsonConverter(typeof(JsonStringEnumConverter<LogLevel>))]
    public LogLevel MinimumLevel { get; init; } = LogLevel.Information;

    public bool FileEnabled { get; init; } = true;

    // The values below are only set in the state file.
    public long FileSizeLimitBytes { get; init; } = 5_000_000;

    public int RetainedFiles { get; init; } = 5;

    public int PageEntries { get; init; } = 5_000;

    public int PageBufferMs { get; init; } = 200;

    public int DropSummaryMs { get; init; } = 1_000;
}
