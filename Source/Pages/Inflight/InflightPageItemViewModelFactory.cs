using System;
using MQTTnet;

namespace mqttMultimeter.Pages.Inflight;

public static class InflightPageItemViewModelFactory
{
    public static InflightPageItemViewModel Create(MqttApplicationMessage message, long number, DateTime timestamp)
    {
        ArgumentNullException.ThrowIfNull(message);

        var itemViewModel = new InflightPageItemViewModel(message)
        {
            Timestamp = timestamp,
            Number = number
        };

        itemViewModel.UserProperties.Load(message.UserProperties);

        return itemViewModel;
    }
}