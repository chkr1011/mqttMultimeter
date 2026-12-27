using Avalonia;
using Avalonia.Controls;

namespace mqttMultimeter.Controls;

public sealed partial class ResponseCardHeaderView : UserControl
{
    public static readonly StyledProperty<bool> AlwaysShowPacketTypeProperty =
        AvaloniaProperty.Register<ResponseCardHeaderView, bool>(nameof(AlwaysShowPacketType));

    public static readonly StyledProperty<string?> PacketTypeToolTipProperty =
        AvaloniaProperty.Register<ResponseCardHeaderView, string?>(nameof(PacketTypeToolTip));

    public static readonly StyledProperty<object?> ExtraBadgesProperty =
        AvaloniaProperty.Register<ResponseCardHeaderView, object?>(nameof(ExtraBadges));

    public static readonly StyledProperty<bool> HasExtraBadgesProperty =
        AvaloniaProperty.Register<ResponseCardHeaderView, bool>(nameof(HasExtraBadges));

    public ResponseCardHeaderView()
    {
        InitializeComponent();
    }

    public bool AlwaysShowPacketType
    {
        get => GetValue(AlwaysShowPacketTypeProperty);
        set => SetValue(AlwaysShowPacketTypeProperty, value);
    }

    public string? PacketTypeToolTip
    {
        get => GetValue(PacketTypeToolTipProperty);
        set => SetValue(PacketTypeToolTipProperty, value);
    }

    public object? ExtraBadges
    {
        get => GetValue(ExtraBadgesProperty);
        set => SetValue(ExtraBadgesProperty, value);
    }

    public bool HasExtraBadges
    {
        get => GetValue(HasExtraBadgesProperty);
        private set => SetValue(HasExtraBadgesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ExtraBadgesProperty)
        {
            HasExtraBadges = change.NewValue is not null;
        }
    }
}
