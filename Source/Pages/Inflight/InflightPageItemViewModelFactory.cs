using MQTTnet;

namespace mqttMultimeter.Pages.Inflight;

public static class InflightPageItemViewModelFactory
{
    public static InflightPageItemViewModel Create(MqttApplicationMessage message, long number, DateTime timestamp)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new InflightPageItemViewModel(message)
        {
            Timestamp = timestamp,
            Number = number
        };
    }
}
