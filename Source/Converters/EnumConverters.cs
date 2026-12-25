using Avalonia.Data.Converters;
using Avalonia.Media;
using MQTTnet.Protocol;

namespace mqttMultimeter.Converters;

public static class EnumConverters
{
    public static readonly IValueConverter ExpandQualityOfServiceValue =
        new FuncValueConverter<MqttQualityOfServiceLevel?, string>(v => v is { } qos ? $"{qos} ({(int)qos})" : string.Empty);

    public static readonly IValueConverter ExpandSubscriptionIdentifiers =
        new FuncValueConverter<IEnumerable<uint>?, string>(v => v is null ? string.Empty : string.Join(", ", v));

    public static readonly IValueConverter BooleanToTextWrapping =
        new FuncValueConverter<bool?, TextWrapping>(v => v is true ? TextWrapping.Wrap : TextWrapping.NoWrap);
}