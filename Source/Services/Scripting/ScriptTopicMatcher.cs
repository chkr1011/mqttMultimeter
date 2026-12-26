using MQTTnet;

namespace mqttMultimeter.Services.Scripting;

public static class ScriptTopicMatcher
{
    public static bool IsMatch(string? topic, string? topicFilter)
    {
        if (string.IsNullOrWhiteSpace(topicFilter) || string.Equals(topicFilter.Trim(), "#", StringComparison.Ordinal))
        {
            return true;
        }

        if (string.IsNullOrEmpty(topic))
        {
            return false;
        }

        try
        {
            return MqttTopicFilterComparer.Compare(topic, topicFilter.Trim()) == MqttTopicFilterCompareResult.IsMatch;
        }
        catch
        {
            return false;
        }
    }
}
