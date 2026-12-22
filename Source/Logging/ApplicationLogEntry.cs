using System;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Logging;

public sealed record ApplicationLogEntry(DateTimeOffset Timestamp, LogLevel Level, string Source, string Message, string? Exception);
