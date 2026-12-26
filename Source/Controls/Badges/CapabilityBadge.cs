using Avalonia;
using Avalonia.Controls.Primitives;

namespace mqttMultimeter.Controls;

public sealed class CapabilityBadge : TemplatedControl
{
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<CapabilityBadge, string?>(nameof(Label));

    public static readonly StyledProperty<bool> IsSupportedProperty =
        AvaloniaProperty.Register<CapabilityBadge, bool>(nameof(IsSupported));

    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public bool IsSupported
    {
        get => GetValue(IsSupportedProperty);
        set => SetValue(IsSupportedProperty, value);
    }
}
