namespace mqttMultimeter.Pages.Inflight.Filtering;

public enum InflightTopicMatchMode
{
    Substring = 0,
    MqttWildcard = 1,
    Regex = 2
}

public enum InflightRetainFilterMode
{
    All = 0,
    RetainedOnly = 1,
    NonRetainedOnly = 2
}

public enum InflightDirectionFilterMode
{
    All = 0,
    ReceivedOnly = 1,
    PublishedOnly = 2
}

public enum InflightTimeRangeMode
{
    All = 0,
    Last1Minute = 1,
    Last5Minutes = 2,
    Last15Minutes = 3,
    Last1Hour = 4,
    Custom = 5
}
