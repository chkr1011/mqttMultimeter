using System.Globalization;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// Classifies and formats standard MQTT <c>$SYS/#</c> broker telemetry topics and payloads.
/// </summary>
public static class SysMetricParser
{
    public const string SysTopicPrefix = "$SYS/";
    public const string SysTopicFilter = "$SYS/#";

    public static bool IsSysTopic(string? topic) =>
        !string.IsNullOrEmpty(topic) && topic.StartsWith(SysTopicPrefix, StringComparison.Ordinal);

    public static SysMetricKind ClassifyTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return SysMetricKind.Unknown;
        }

        var normalized = topic.Trim();
        if (!normalized.StartsWith(SysTopicPrefix, StringComparison.Ordinal))
        {
            return SysMetricKind.Unknown;
        }

        return normalized switch
        {
            "$SYS/broker/version" => SysMetricKind.BrokerVersion,
            "$SYS/broker/uptime" => SysMetricKind.BrokerUptime,

            "$SYS/broker/clients/connected" or "$SYS/broker/clients/active" => SysMetricKind.ClientsConnected,
            "$SYS/broker/clients/disconnected" or "$SYS/broker/clients/inactive" => SysMetricKind.ClientsDisconnected,
            "$SYS/broker/clients/total" => SysMetricKind.ClientsTotal,

            "$SYS/broker/subscriptions/count" => SysMetricKind.SubscriptionsCount,
            "$SYS/broker/retained messages/count" or "$SYS/broker/retained/count" => SysMetricKind.RetainedMessagesCount,
            "$SYS/broker/heap/current" or "$SYS/broker/memory/current" => SysMetricKind.HeapCurrent,

            "$SYS/broker/load/messages/received/1min" or "$SYS/broker/load/publish/received/1min" => SysMetricKind.MessagesReceived1Min,
            "$SYS/broker/load/messages/received/5min" or "$SYS/broker/load/publish/received/5min" => SysMetricKind.MessagesReceived5Min,
            "$SYS/broker/load/messages/received/15min" or "$SYS/broker/load/publish/received/15min" => SysMetricKind.MessagesReceived15Min,

            "$SYS/broker/load/messages/sent/1min" or "$SYS/broker/load/publish/sent/1min" => SysMetricKind.MessagesSent1Min,
            "$SYS/broker/load/messages/sent/5min" or "$SYS/broker/load/publish/sent/5min" => SysMetricKind.MessagesSent5Min,
            "$SYS/broker/load/messages/sent/15min" or "$SYS/broker/load/publish/sent/15min" => SysMetricKind.MessagesSent15Min,

            "$SYS/broker/load/bytes/received/1min" => SysMetricKind.BytesReceived1Min,
            "$SYS/broker/load/bytes/received/5min" => SysMetricKind.BytesReceived5Min,
            "$SYS/broker/load/bytes/received/15min" => SysMetricKind.BytesReceived15Min,

            "$SYS/broker/load/bytes/sent/1min" => SysMetricKind.BytesSent1Min,
            "$SYS/broker/load/bytes/sent/5min" => SysMetricKind.BytesSent5Min,
            "$SYS/broker/load/bytes/sent/15min" => SysMetricKind.BytesSent15Min,

            "$SYS/broker/messages/received" => SysMetricKind.MessagesReceivedTotal,
            "$SYS/broker/messages/sent" => SysMetricKind.MessagesSentTotal,
            "$SYS/broker/bytes/received" => SysMetricKind.BytesReceivedTotal,
            "$SYS/broker/bytes/sent" => SysMetricKind.BytesSentTotal,
            "$SYS/broker/publish/messages/dropped" => SysMetricKind.PublishDroppedTotal,

            _ => ClassifyBySuffix(normalized)
        };
    }

    static SysMetricKind ClassifyBySuffix(string topic)
    {
        if (topic.EndsWith("/version", StringComparison.OrdinalIgnoreCase))
        {
            return SysMetricKind.BrokerVersion;
        }

        if (topic.EndsWith("/uptime", StringComparison.OrdinalIgnoreCase))
        {
            return SysMetricKind.BrokerUptime;
        }

        if (topic.EndsWith("/clients/connected", StringComparison.OrdinalIgnoreCase))
        {
            return SysMetricKind.ClientsConnected;
        }

        if (topic.EndsWith("/subscriptions/count", StringComparison.OrdinalIgnoreCase))
        {
            return SysMetricKind.SubscriptionsCount;
        }

        return SysMetricKind.Unknown;
    }

    /// <summary>
    /// Converts a raw <c>$SYS/broker/...</c> topic path into a compact human-readable card title.
    /// </summary>
    public static string CreateDisplayTitle(string topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return "$SYS Metric";
        }

        var trimmed = topic.Trim();
        if (trimmed.StartsWith("$SYS/broker/", StringComparison.Ordinal))
        {
            trimmed = trimmed["$SYS/broker/".Length..];
        }
        else if (trimmed.StartsWith("$SYS/", StringComparison.Ordinal))
        {
            trimmed = trimmed["$SYS/".Length..];
        }

        var parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
            {
                parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i][1..];
            }
        }

        return parts.Length == 0 ? topic : string.Join(" · ", parts);
    }

    /// <summary>
    /// Extracts a numeric value from a <c>$SYS</c> payload string, tolerating trailing unit labels
    /// such as <c>"12345 seconds"</c> or <c>"1048576 bytes"</c>.
    /// </summary>
    public static bool TryParseNumericPayload(string? payload, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        var span = payload.AsSpan().Trim();
        if (double.TryParse(span, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value))
        {
            return true;
        }

        var spaceIndex = span.IndexOf(' ');
        if (spaceIndex > 0)
        {
            var token = span[..spaceIndex];
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value))
            {
                return true;
            }
        }

        value = 0;
        return false;
    }

    public static string FormatNumber(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000_000)
        {
            return (value / 1_000_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "G";
        }

        if (abs >= 1_000_000)
        {
            return (value / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }

        if (abs >= 10_000)
        {
            return (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        }

        if (Math.Abs(value - Math.Round(value)) < 0.005)
        {
            return Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string FormatBytes(double bytes)
    {
        var abs = Math.Abs(bytes);
        if (abs >= 1024d * 1024d * 1024d)
        {
            return (bytes / (1024d * 1024d * 1024d)).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        }

        if (abs >= 1024d * 1024d)
        {
            return (bytes / (1024d * 1024d)).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        }

        if (abs >= 1024d)
        {
            return (bytes / 1024d).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        }

        return Math.Round(bytes).ToString("0", CultureInfo.InvariantCulture) + " B";
    }

    public static string FormatUptime(string? rawPayload)
    {
        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            return "—";
        }

        if (TryParseNumericPayload(rawPayload, out var seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds)
        {
            var ts = TimeSpan.FromSeconds(seconds);
            if (ts.TotalDays >= 1)
            {
                return $"{(int)ts.TotalDays}d {ts.Hours}h {ts.Minutes}m";
            }

            if (ts.TotalHours >= 1)
            {
                return $"{ts.Hours}h {ts.Minutes}m {ts.Seconds}s";
            }

            return $"{ts.Minutes}m {ts.Seconds}s";
        }

        return rawPayload.Trim();
    }
}
