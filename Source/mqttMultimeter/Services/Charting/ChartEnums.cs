namespace mqttMultimeter.Services.Charting;

public enum ChartYAxis
{
    Left = 0,
    Right = 1
}

public enum ChartInterpolationMode
{
    Linear = 0,
    Stepped = 1,
    Smooth = 2
}

public enum PlottableFieldKind
{
    Number = 0,
    Boolean = 1,
    DiscreteState = 2
}

public sealed record DiscoveredPlottableField(
    string JsonPath,
    string DisplayName,
    PlottableFieldKind Kind,
    string PreviewValue,
    double? NumericValue);
