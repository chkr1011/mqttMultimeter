using Avalonia;
using Avalonia.Controls;

namespace mqttMultimeter.Controls;

public sealed partial class ResponseEmptyStateView : UserControl
{
    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<ResponseEmptyStateView, string?>(nameof(Message));

    public ResponseEmptyStateView()
    {
        InitializeComponent();
    }

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
