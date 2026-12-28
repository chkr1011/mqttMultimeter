namespace mqttMultimeter.Pages.Inflight.Filtering;

public sealed class InflightFilterCriteria
{
    public string TopicQuery { get; set; } = string.Empty;

    public InflightTopicMatchMode TopicMatchMode { get; set; } = InflightTopicMatchMode.Substring;

    public string PayloadQuery { get; set; } = string.Empty;

    public bool PayloadCaseSensitive { get; set; }

    public bool PayloadUseRegex { get; set; }

    public bool IncludeQos0 { get; set; } = true;

    public bool IncludeQos1 { get; set; } = true;

    public bool IncludeQos2 { get; set; } = true;

    public InflightRetainFilterMode RetainMode { get; set; } = InflightRetainFilterMode.All;

    public InflightDirectionFilterMode DirectionMode { get; set; } = InflightDirectionFilterMode.All;

    public bool PinnedOnly { get; set; }

    public string UserPropertyKey { get; set; } = string.Empty;

    public string UserPropertyValue { get; set; } = string.Empty;

    public InflightTimeRangeMode TimeRangeMode { get; set; } = InflightTimeRangeMode.All;

    public string CustomTimeFromText { get; set; } = string.Empty;

    public string CustomTimeToText { get; set; } = string.Empty;

    public List<string> ExcludedTopics { get; set; } = [];

    public int CountActiveCriteria()
    {
        var count = 0;

        if (!string.IsNullOrWhiteSpace(TopicQuery))
        {
            count++;
        }

        if (!string.IsNullOrWhiteSpace(PayloadQuery))
        {
            count++;
        }

        if (!IncludeQos0 || !IncludeQos1 || !IncludeQos2)
        {
            count++;
        }

        if (RetainMode != InflightRetainFilterMode.All)
        {
            count++;
        }

        if (DirectionMode != InflightDirectionFilterMode.All)
        {
            count++;
        }

        if (PinnedOnly)
        {
            count++;
        }

        if (!string.IsNullOrWhiteSpace(UserPropertyKey) || !string.IsNullOrWhiteSpace(UserPropertyValue))
        {
            count++;
        }

        if (TimeRangeMode != InflightTimeRangeMode.All)
        {
            count++;
        }

        if (ExcludedTopics.Count > 0)
        {
            count++;
        }

        return count;
    }

    public bool HasActiveCriteria => CountActiveCriteria() > 0;

    public InflightFilterCriteria Clone()
    {
        return new InflightFilterCriteria
        {
            TopicQuery = TopicQuery,
            TopicMatchMode = TopicMatchMode,
            PayloadQuery = PayloadQuery,
            PayloadCaseSensitive = PayloadCaseSensitive,
            PayloadUseRegex = PayloadUseRegex,
            IncludeQos0 = IncludeQos0,
            IncludeQos1 = IncludeQos1,
            IncludeQos2 = IncludeQos2,
            RetainMode = RetainMode,
            DirectionMode = DirectionMode,
            PinnedOnly = PinnedOnly,
            UserPropertyKey = UserPropertyKey,
            UserPropertyValue = UserPropertyValue,
            TimeRangeMode = TimeRangeMode,
            CustomTimeFromText = CustomTimeFromText,
            CustomTimeToText = CustomTimeToText,
            ExcludedTopics = [.. ExcludedTopics]
        };
    }
}
