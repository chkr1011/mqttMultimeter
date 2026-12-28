using System.Collections.Concurrent;
using Avalonia.Media;
using MQTTnet;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed record SubscriptionColorOption(string Name, string Hex)
{
    public IBrush? Brush => SubscriptionColorPalette.GetBrush(Hex);
}

public sealed record SubscriptionTagRule(
    string SubscriptionName,
    string TopicFilter,
    string ColorHex,
    int SpecificityScore);

public static class SubscriptionColorPalette
{
    static readonly ConcurrentDictionary<string, IBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<SubscriptionColorOption> Presets { get; } =
    [
        new("Blue", "#2563EB"),
        new("Emerald", "#10B981"),
        new("Amber", "#F59E0B"),
        new("Violet", "#8B5CF6"),
        new("Cyan", "#06B6D4"),
        new("Rose", "#F43F5E"),
        new("Orange", "#F97316"),
        new("Teal", "#14B8A6")
    ];

    public static bool TryNormalizeHexColor(string? input, out string? normalized)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            normalized = null;
            return true;
        }

        var trimmed = input.Trim();
        var raw = trimmed.StartsWith('#') ? trimmed[1..] : trimmed;

        if (raw.Length == 3 && IsAllHex(raw))
        {
            normalized = $"#{char.ToUpperInvariant(raw[0])}{char.ToUpperInvariant(raw[0])}" +
                         $"{char.ToUpperInvariant(raw[1])}{char.ToUpperInvariant(raw[1])}" +
                         $"{char.ToUpperInvariant(raw[2])}{char.ToUpperInvariant(raw[2])}";
            return true;
        }

        if ((raw.Length == 6 || raw.Length == 8) && IsAllHex(raw))
        {
            normalized = "#" + raw.ToUpperInvariant();
            return true;
        }

        normalized = null;
        return false;
    }

    public static IBrush? GetBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || !TryNormalizeHexColor(hex, out var normalized) || normalized is null)
        {
            return null;
        }

        return BrushCache.GetOrAdd(normalized, static key =>
        {
            var color = Color.Parse(key);
            return new SolidColorBrush(color).ToImmutable();
        });
    }

    public static int ComputeTopicFilterSpecificity(string topicFilter)
    {
        if (string.IsNullOrEmpty(topicFilter))
        {
            return 0;
        }

        var segments = topicFilter.Split('/');
        var hasMultiWildcard = false;
        var singleWildcards = 0;
        var exactSegments = 0;

        foreach (var segment in segments)
        {
            if (segment == "#")
            {
                hasMultiWildcard = true;
            }
            else if (segment == "+")
            {
                singleWildcards++;
            }
            else
            {
                exactSegments++;
            }
        }

        if (!hasMultiWildcard && singleWildcards == 0)
        {
            return 10_000 + segments.Length * 100 + Math.Min(topicFilter.Length, 99);
        }

        if (!hasMultiWildcard)
        {
            return 5_000 + exactSegments * 100 - singleWildcards * 10 + segments.Length;
        }

        return Math.Max(1, exactSegments * 100 - singleWildcards * 10 + segments.Length);
    }

    public static SubscriptionTagRule? MatchColorTag(string topic, IReadOnlyList<SubscriptionTagRule> orderedRules)
    {
        if (string.IsNullOrEmpty(topic) || orderedRules.Count == 0)
        {
            return null;
        }

        for (var i = 0; i < orderedRules.Count; i++)
        {
            var rule = orderedRules[i];
            if (MqttTopicFilterComparer.Compare(topic, rule.TopicFilter) == MqttTopicFilterCompareResult.IsMatch)
            {
                return rule;
            }
        }

        return null;
    }

    static bool IsAllHex(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (!Uri.IsHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }
}
