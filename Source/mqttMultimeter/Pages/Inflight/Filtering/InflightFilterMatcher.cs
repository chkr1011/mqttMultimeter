using System.Globalization;
using System.Text.RegularExpressions;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Pages.Inflight.Filtering;

public sealed class InflightFilterMatcher
{
    static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    static readonly string[] TimeOnlyFormats =
    [
        "H:mm",
        "HH:mm",
        "H:mm:ss",
        "HH:mm:ss",
        "H:mm:ss.fff",
        "HH:mm:ss.fff"
    ];

    static readonly string[] FullDateTimeFormats =
    [
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-ddTHH:mm",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss.fff"
    ];

    readonly string? _topicQuery;
    readonly InflightTopicMatchMode _topicMatchMode;
    readonly Regex? _topicRegex;

    readonly string? _payloadQuery;
    readonly bool _payloadCaseSensitive;
    readonly bool _payloadUseRegex;
    readonly Regex? _payloadRegex;

    readonly bool _includeQos0;
    readonly bool _includeQos1;
    readonly bool _includeQos2;
    readonly InflightRetainFilterMode _retainMode;
    readonly InflightDirectionFilterMode _directionMode;
    readonly bool _pinnedOnly;

    readonly string? _userPropertyKey;
    readonly string? _userPropertyValue;

    readonly DateTime? _minTimestamp;
    readonly DateTime? _maxTimestamp;
    readonly TimeSpan? _relativeTimeWindow;
    readonly DateTime? _fixedReferenceNow;

    readonly string[] _excludedTopics;

    InflightFilterMatcher(
        string? topicQuery,
        InflightTopicMatchMode topicMatchMode,
        Regex? topicRegex,
        string? payloadQuery,
        bool payloadCaseSensitive,
        bool payloadUseRegex,
        Regex? payloadRegex,
        bool includeQos0,
        bool includeQos1,
        bool includeQos2,
        InflightRetainFilterMode retainMode,
        InflightDirectionFilterMode directionMode,
        bool pinnedOnly,
        string? userPropertyKey,
        string? userPropertyValue,
        DateTime? minTimestamp,
        DateTime? maxTimestamp,
        TimeSpan? relativeTimeWindow,
        DateTime? fixedReferenceNow,
        string[] excludedTopics)
    {
        _topicQuery = topicQuery;
        _topicMatchMode = topicMatchMode;
        _topicRegex = topicRegex;
        _payloadQuery = payloadQuery;
        _payloadCaseSensitive = payloadCaseSensitive;
        _payloadUseRegex = payloadUseRegex;
        _payloadRegex = payloadRegex;
        _includeQos0 = includeQos0;
        _includeQos1 = includeQos1;
        _includeQos2 = includeQos2;
        _retainMode = retainMode;
        _directionMode = directionMode;
        _pinnedOnly = pinnedOnly;
        _userPropertyKey = userPropertyKey;
        _userPropertyValue = userPropertyValue;
        _minTimestamp = minTimestamp;
        _maxTimestamp = maxTimestamp;
        _relativeTimeWindow = relativeTimeWindow;
        _fixedReferenceNow = fixedReferenceNow;
        _excludedTopics = excludedTopics;
    }

    public static InflightFilterMatcher Create(
        InflightFilterCriteria criteria,
        out string? validationError,
        DateTime? referenceNow = null)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var errors = new List<string>(3);
        var now = referenceNow ?? DateTime.Now;

        string? topicQuery = string.IsNullOrWhiteSpace(criteria.TopicQuery) ? null : criteria.TopicQuery.Trim();
        Regex? topicRegex = null;
        if (topicQuery is not null && criteria.TopicMatchMode == InflightTopicMatchMode.Regex)
        {
            try
            {
                topicRegex = new Regex(
                    topicQuery,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
                    RegexTimeout);
            }
            catch (ArgumentException ex)
            {
                errors.Add($"Topic regex: {ex.Message}");
                // Keep view responsive without throwing while the user finishes editing the regex.
                topicQuery = null;
            }
        }

        string? payloadQuery = string.IsNullOrEmpty(criteria.PayloadQuery) ? null : criteria.PayloadQuery;
        Regex? payloadRegex = null;
        if (payloadQuery is not null && criteria.PayloadUseRegex)
        {
            try
            {
                var options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
                if (!criteria.PayloadCaseSensitive)
                {
                    options |= RegexOptions.IgnoreCase;
                }

                payloadRegex = new Regex(payloadQuery, options, RegexTimeout);
            }
            catch (ArgumentException ex)
            {
                errors.Add($"Payload regex: {ex.Message}");
                payloadQuery = null;
            }
        }

        DateTime? minTimestamp = null;
        DateTime? maxTimestamp = null;
        TimeSpan? relativeTimeWindow = null;
        switch (criteria.TimeRangeMode)
        {
            case InflightTimeRangeMode.Last1Minute:
                relativeTimeWindow = TimeSpan.FromMinutes(1);
                break;
            case InflightTimeRangeMode.Last5Minutes:
                relativeTimeWindow = TimeSpan.FromMinutes(5);
                break;
            case InflightTimeRangeMode.Last15Minutes:
                relativeTimeWindow = TimeSpan.FromMinutes(15);
                break;
            case InflightTimeRangeMode.Last1Hour:
                relativeTimeWindow = TimeSpan.FromHours(1);
                break;
            case InflightTimeRangeMode.Custom:
                if (!TryParseTimestamp(criteria.CustomTimeFromText, now, out minTimestamp, out var fromError) && fromError is not null)
                {
                    errors.Add($"From time: {fromError}");
                }

                if (!TryParseTimestamp(criteria.CustomTimeToText, now, out maxTimestamp, out var toError) && toError is not null)
                {
                    errors.Add($"To time: {toError}");
                }

                if (minTimestamp.HasValue && maxTimestamp.HasValue && minTimestamp.Value > maxTimestamp.Value)
                {
                    errors.Add("Time range: 'From' must be earlier than or equal to 'To'.");
                }

                break;
        }

        var excluded = criteria.ExcludedTopics is { Count: > 0 }
            ? criteria.ExcludedTopics
                .Where(static t => !string.IsNullOrWhiteSpace(t))
                .Select(static t => t.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray()
            : [];

        var propKey = string.IsNullOrWhiteSpace(criteria.UserPropertyKey) ? null : criteria.UserPropertyKey.Trim();
        var propValue = string.IsNullOrWhiteSpace(criteria.UserPropertyValue) ? null : criteria.UserPropertyValue.Trim();

        validationError = errors.Count == 0 ? null : string.Join(" | ", errors);

        return new InflightFilterMatcher(
            topicQuery,
            criteria.TopicMatchMode,
            topicRegex,
            payloadQuery,
            criteria.PayloadCaseSensitive,
            criteria.PayloadUseRegex,
            payloadRegex,
            criteria.IncludeQos0,
            criteria.IncludeQos1,
            criteria.IncludeQos2,
            criteria.RetainMode,
            criteria.DirectionMode,
            criteria.PinnedOnly,
            propKey,
            propValue,
            minTimestamp,
            maxTimestamp,
            relativeTimeWindow,
            referenceNow,
            excluded);
    }

    public bool IsMatch(InflightPageItemViewModel item)
    {
        if (_pinnedOnly && !item.IsPinned)
        {
            return false;
        }

        if (_directionMode == InflightDirectionFilterMode.ReceivedOnly && item.Direction != InflightMessageDirection.Received)
        {
            return false;
        }

        if (_directionMode == InflightDirectionFilterMode.PublishedOnly && item.Direction != InflightMessageDirection.Published)
        {
            return false;
        }

        var qosMatches = item.QualityOfServiceLevel switch
        {
            MqttQualityOfServiceLevel.AtMostOnce => _includeQos0,
            MqttQualityOfServiceLevel.AtLeastOnce => _includeQos1,
            MqttQualityOfServiceLevel.ExactlyOnce => _includeQos2,
            _ => true
        };
        if (!qosMatches)
        {
            return false;
        }

        if (_retainMode == InflightRetainFilterMode.RetainedOnly && !item.Retain)
        {
            return false;
        }

        if (_retainMode == InflightRetainFilterMode.NonRetainedOnly && item.Retain)
        {
            return false;
        }

        if (_relativeTimeWindow.HasValue)
        {
            var cutoff = (_fixedReferenceNow ?? DateTime.Now) - _relativeTimeWindow.Value;
            if (item.Timestamp < cutoff)
            {
                return false;
            }
        }

        if (_minTimestamp.HasValue && item.Timestamp < _minTimestamp.Value)
        {
            return false;
        }

        if (_maxTimestamp.HasValue && item.Timestamp > _maxTimestamp.Value)
        {
            return false;
        }

        if (_excludedTopics.Length > 0 && IsTopicExcluded(item.Topic, _excludedTopics))
        {
            return false;
        }

        if (_topicQuery is not null && !MatchesTopic(item.Topic))
        {
            return false;
        }

        if ((_userPropertyKey is not null || _userPropertyValue is not null) && !MatchesUserProperties(item))
        {
            return false;
        }

        if (_payloadQuery is not null && !MatchesPayload(item))
        {
            return false;
        }

        return true;
    }

    public static string BuildPrefixPattern(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return string.Empty;
        }

        var trimmed = topic.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return "#";
        }

        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash > 0
            ? trimmed[..lastSlash] + "/#"
            : trimmed + "/#";
    }

    public static IReadOnlyList<string> BuildBroaderPrefixPatterns(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return [];
        }

        var trimmed = topic.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return [];
        }

        var segments = trimmed.Split('/');
        if (segments.Length <= 2)
        {
            return [];
        }

        // Exclude the immediate parent prefix (segments.Length - 1) since BuildPrefixPattern already offers it directly.
        var patterns = new List<string>(segments.Length - 2);
        for (var len = segments.Length - 2; len >= 1; len--)
        {
            patterns.Add(string.Join('/', segments, 0, len) + "/#");
        }

        return patterns;
    }

    public static bool IsTopicExcluded(string topic, IReadOnlyList<string> excludedPatterns)
    {
        if (string.IsNullOrEmpty(topic) || excludedPatterns.Count == 0)
        {
            return false;
        }

        for (var i = 0; i < excludedPatterns.Count; i++)
        {
            var pattern = excludedPatterns[i];
            if (string.Equals(topic, pattern, StringComparison.Ordinal))
            {
                return true;
            }

            if (MqttTopicFilterComparer.Compare(topic, pattern) == MqttTopicFilterCompareResult.IsMatch)
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryParseTimestamp(
        string? input,
        DateTime referenceDate,
        out DateTime? parsed,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            parsed = null;
            return true;
        }

        var trimmed = input.Trim();

        if (DateTime.TryParseExact(
                trimmed,
                TimeOnlyFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var timeOnly))
        {
            parsed = referenceDate.Date.Add(timeOnly.TimeOfDay);
            return true;
        }

        if (DateTime.TryParseExact(
                trimmed,
                FullDateTimeFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var fullDate))
        {
            parsed = fullDate;
            return true;
        }

        if (DateTime.TryParse(trimmed, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out var localDate))
        {
            parsed = localDate;
            return true;
        }

        parsed = null;
        error = "Use HH:mm:ss or yyyy-MM-dd HH:mm:ss";
        return false;
    }

    bool MatchesTopic(string topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return false;
        }

        return _topicMatchMode switch
        {
            InflightTopicMatchMode.Substring => topic.Contains(_topicQuery!, StringComparison.OrdinalIgnoreCase),
            InflightTopicMatchMode.MqttWildcard => MqttTopicFilterComparer.Compare(topic, _topicQuery!) == MqttTopicFilterCompareResult.IsMatch,
            InflightTopicMatchMode.Regex => SafeRegexMatch(_topicRegex, topic),
            _ => false
        };
    }

    bool MatchesPayload(InflightPageItemViewModel item)
    {
        var text = item.GetSearchablePayloadText();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (_payloadUseRegex)
        {
            return SafeRegexMatch(_payloadRegex, text);
        }

        var comparison = _payloadCaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return text.Contains(_payloadQuery!, comparison);
    }

    bool MatchesUserProperties(InflightPageItemViewModel item)
    {
        var properties = item.GetSearchableUserProperties();
        if (properties.Length == 0)
        {
            return false;
        }

        for (var i = 0; i < properties.Length; i++)
        {
            var (name, value) = properties[i];
            var keyOk = _userPropertyKey is null ||
                        name.Contains(_userPropertyKey, StringComparison.OrdinalIgnoreCase);
            var valueOk = _userPropertyValue is null ||
                          value.Contains(_userPropertyValue, StringComparison.OrdinalIgnoreCase);

            if (keyOk && valueOk)
            {
                return true;
            }
        }

        return false;
    }

    static bool SafeRegexMatch(Regex? regex, string input)
    {
        if (regex is null)
        {
            return false;
        }

        try
        {
            return regex.IsMatch(input);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
