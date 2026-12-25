using Avalonia.Data.Converters;

namespace mqttMultimeter.Converters;

public static class ObjectConverter
{
    public static IValueConverter IsNotNull { get; } = new FuncValueConverter<object?, bool>(p => p is not null);
    public static IValueConverter IsNull { get; } = new FuncValueConverter<object?, bool>(p => p is null);
}