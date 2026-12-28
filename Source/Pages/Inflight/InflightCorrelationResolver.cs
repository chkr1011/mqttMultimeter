namespace mqttMultimeter.Pages.Inflight;

public static class InflightCorrelationResolver
{
    public static bool AreCorrelated(InflightPageItemViewModel first, InflightPageItemViewModel second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        if (ReferenceEquals(first, second))
        {
            return false;
        }

        // When both messages carry MQTT 5.0 Correlation Data, equality is authoritative.
        if (first.CorrelationKey is not null && second.CorrelationKey is not null)
        {
            return string.Equals(first.CorrelationKey, second.CorrelationKey, StringComparison.Ordinal);
        }

        // Otherwise, correlate Request -> Response via MQTT 5.0 Response Topic.
        if (first.HasResponseTopic
            && string.Equals(first.ResponseTopic, second.Topic, StringComparison.Ordinal)
            && second.Number > first.Number)
        {
            return true;
        }

        if (second.HasResponseTopic
            && string.Equals(second.ResponseTopic, first.Topic, StringComparison.Ordinal)
            && first.Number > second.Number)
        {
            return true;
        }

        return false;
    }

    public static IReadOnlyList<InflightPageItemViewModel> FindCorrelatedItems(
        InflightPageItemViewModel source,
        IEnumerable<InflightPageItemViewModel> candidates)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(candidates);

        var matches = new List<InflightPageItemViewModel>();
        foreach (var candidate in candidates)
        {
            if (AreCorrelated(source, candidate))
            {
                matches.Add(candidate);
            }
        }

        matches.Sort(static (a, b) => a.Number.CompareTo(b.Number));
        return matches;
    }

    public static (InflightPageItemViewModel? Target, string ActionLabel) ResolveJumpTarget(
        InflightPageItemViewModel source,
        IReadOnlyList<InflightPageItemViewModel> correlatedItems)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(correlatedItems);

        if (correlatedItems.Count == 0)
        {
            return (null, "Jump to Correlated");
        }

        // If the source declares a ResponseTopic, prefer jumping forward to the matching response.
        if (source.HasResponseTopic)
        {
            var responseTarget = correlatedItems.FirstOrDefault(
                c => c.Number > source.Number && string.Equals(c.Topic, source.ResponseTopic, StringComparison.Ordinal));
            if (responseTarget is not null)
            {
                return (responseTarget, "Jump to Response");
            }
        }

        // If any earlier correlated item declared this message's Topic as its ResponseTopic, jump back to that request.
        var requestTarget = correlatedItems.LastOrDefault(
            c => c.Number < source.Number && c.HasResponseTopic && string.Equals(c.ResponseTopic, source.Topic, StringComparison.Ordinal));
        if (requestTarget is not null)
        {
            return (requestTarget, "Jump to Request");
        }

        // Generic CorrelationData linking: cycle forward to the next correlated item, wrapping around.
        var nextAfter = correlatedItems.FirstOrDefault(c => c.Number > source.Number);
        if (nextAfter is not null)
        {
            return (nextAfter, "Jump to Response");
        }

        return (correlatedItems[0], "Jump to Request");
    }
}
