using System.Text.RegularExpressions;
using MQTTnet;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed class TopicExplorerFilterMatcher
{
    static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    readonly string _query;
    readonly TopicExplorerFilterMode _mode;
    readonly bool _searchPayload;
    readonly Regex? _regex;

    TopicExplorerFilterMatcher(string query, TopicExplorerFilterMode mode, bool searchPayload, Regex? regex)
    {
        _query = query;
        _mode = mode;
        _searchPayload = searchPayload;
        _regex = regex;
    }

    public static bool TryCreate(
        string? query,
        TopicExplorerFilterMode mode,
        bool searchPayload,
        out TopicExplorerFilterMatcher? matcher,
        out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(query))
        {
            matcher = null;
            return true;
        }

        var trimmed = query.Trim();

        if (mode == TopicExplorerFilterMode.Regex)
        {
            try
            {
                var regex = new Regex(
                    trimmed,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
                    RegexTimeout);

                matcher = new TopicExplorerFilterMatcher(trimmed, mode, searchPayload, regex);
                return true;
            }
            catch (ArgumentException exception)
            {
                matcher = null;
                error = exception.Message;
                return false;
            }
        }

        matcher = new TopicExplorerFilterMatcher(trimmed, mode, searchPayload, null);
        return true;
    }

    public bool IsMatch(string fullTopic, string? latestPayloadText)
    {
        if (MatchesTopic(fullTopic))
        {
            return true;
        }

        if (_searchPayload && !string.IsNullOrEmpty(latestPayloadText))
        {
            return MatchesPayload(latestPayloadText);
        }

        return false;
    }

    bool MatchesTopic(string fullTopic)
    {
        if (string.IsNullOrEmpty(fullTopic))
        {
            return false;
        }

        return _mode switch
        {
            TopicExplorerFilterMode.Substring => fullTopic.Contains(_query, StringComparison.OrdinalIgnoreCase),
            TopicExplorerFilterMode.MqttWildcard => MqttTopicFilterComparer.Compare(fullTopic, _query) == MqttTopicFilterCompareResult.IsMatch,
            TopicExplorerFilterMode.Regex => SafeRegexMatch(fullTopic),
            _ => false
        };
    }

    bool MatchesPayload(string payloadText)
    {
        return _mode switch
        {
            TopicExplorerFilterMode.Regex => SafeRegexMatch(payloadText),
            // In both Substring and MqttWildcard modes, payload search performs case-insensitive substring matching.
            _ => payloadText.Contains(_query, StringComparison.OrdinalIgnoreCase)
        };
    }

    bool SafeRegexMatch(string input)
    {
        if (_regex is null)
        {
            return false;
        }

        try
        {
            return _regex.IsMatch(input);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
