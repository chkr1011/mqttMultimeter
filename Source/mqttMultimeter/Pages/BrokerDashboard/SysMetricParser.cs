using System.Globalization;
using mqttMultimeter.Text;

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

    public static Func<double, string> GetSuggestedValueFormatter(string topic)
    {
        return topic.Contains("bytes", StringComparison.OrdinalIgnoreCase)
               || topic.Contains("heap", StringComparison.OrdinalIgnoreCase)
               || topic.Contains("memory", StringComparison.OrdinalIgnoreCase)
            ? FormatBytes
            : FormatNumber;
    }

    public static SysMetricKind ClassifyTopic(string? topic) =>
        ClassifyTopicWithPriority(topic).Kind;

    public static (SysMetricKind Kind, bool IsFallback) ClassifyTopicWithPriority(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return (SysMetricKind.Unknown, false);
        }

        var normalized = topic.Trim();
        if (!normalized.StartsWith(SysTopicPrefix, StringComparison.Ordinal))
        {
            return (SysMetricKind.Unknown, false);
        }

        return normalized switch
        {
            "$SYS/broker/version" => (SysMetricKind.BrokerVersion, false),
            "$SYS/broker/uptime" => (SysMetricKind.BrokerUptime, false),

            "$SYS/broker/clients/connected" => (SysMetricKind.ClientsConnected, false),
            "$SYS/broker/clients/active" => (SysMetricKind.ClientsConnected, true),
            "$SYS/broker/clients/disconnected" => (SysMetricKind.ClientsDisconnected, false),
            "$SYS/broker/clients/inactive" => (SysMetricKind.ClientsDisconnected, true),
            "$SYS/broker/clients/total" => (SysMetricKind.ClientsTotal, false),

            "$SYS/broker/subscriptions/count" => (SysMetricKind.SubscriptionsCount, false),
            "$SYS/broker/retained messages/count" => (SysMetricKind.RetainedMessagesCount, false),
            "$SYS/broker/retained/count" => (SysMetricKind.RetainedMessagesCount, true),
            "$SYS/broker/heap/current" => (SysMetricKind.HeapCurrent, false),
            "$SYS/broker/memory/current" => (SysMetricKind.HeapCurrent, true),

            "$SYS/broker/load/messages/received/1min" => (SysMetricKind.MessagesReceived1Min, false),
            "$SYS/broker/load/publish/received/1min" => (SysMetricKind.MessagesReceived1Min, true),
            "$SYS/broker/load/messages/received/5min" => (SysMetricKind.MessagesReceived5Min, false),
            "$SYS/broker/load/publish/received/5min" => (SysMetricKind.MessagesReceived5Min, true),
            "$SYS/broker/load/messages/received/15min" => (SysMetricKind.MessagesReceived15Min, false),
            "$SYS/broker/load/publish/received/15min" => (SysMetricKind.MessagesReceived15Min, true),

            "$SYS/broker/load/messages/sent/1min" => (SysMetricKind.MessagesSent1Min, false),
            "$SYS/broker/load/publish/sent/1min" => (SysMetricKind.MessagesSent1Min, true),
            "$SYS/broker/load/messages/sent/5min" => (SysMetricKind.MessagesSent5Min, false),
            "$SYS/broker/load/publish/sent/5min" => (SysMetricKind.MessagesSent5Min, true),
            "$SYS/broker/load/messages/sent/15min" => (SysMetricKind.MessagesSent15Min, false),
            "$SYS/broker/load/publish/sent/15min" => (SysMetricKind.MessagesSent15Min, true),

            "$SYS/broker/load/bytes/received/1min" => (SysMetricKind.BytesReceived1Min, false),
            "$SYS/broker/load/bytes/received/5min" => (SysMetricKind.BytesReceived5Min, false),
            "$SYS/broker/load/bytes/received/15min" => (SysMetricKind.BytesReceived15Min, false),

            "$SYS/broker/load/bytes/sent/1min" => (SysMetricKind.BytesSent1Min, false),
            "$SYS/broker/load/bytes/sent/5min" => (SysMetricKind.BytesSent5Min, false),
            "$SYS/broker/load/bytes/sent/15min" => (SysMetricKind.BytesSent15Min, false),

            "$SYS/broker/messages/received" => (SysMetricKind.MessagesReceivedTotal, false),
            "$SYS/broker/messages/sent" => (SysMetricKind.MessagesSentTotal, false),
            "$SYS/broker/bytes/received" => (SysMetricKind.BytesReceivedTotal, false),
            "$SYS/broker/bytes/sent" => (SysMetricKind.BytesSentTotal, false),
            "$SYS/broker/publish/messages/dropped" => (SysMetricKind.PublishDroppedTotal, false),

            _ => (ClassifyBySuffix(normalized), false)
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

    public static string FormatNumber(double value) => MetricNumberFormatter.FormatNumber(value);

    public static string FormatBytes(double bytes) => ByteSizeFormatter.FormatBytes(bytes);

    public static string FormatUptime(string? rawPayload)
    {
        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            return "—";
        }

        if (TryParseNumericPayload(rawPayload, out var seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds)
        {
            return MetricNumberFormatter.FormatDuration(seconds);
        }

        return rawPayload.Trim();
    }
}
