using Avalonia;
using Avalonia.Controls.Primitives;

namespace mqttMultimeter.Controls;

public sealed class PacketDirectionBadge : TemplatedControl
{
    public static readonly StyledProperty<bool> IsInboundProperty =
        AvaloniaProperty.Register<PacketDirectionBadge, bool>(nameof(IsInbound));

    public bool IsInbound
    {
        get => GetValue(IsInboundProperty);
        set => SetValue(IsInboundProperty, value);
    }
}
