using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace mqttMultimeter.Controls;

public sealed class CategorySidebarItem : TemplatedControl
{
    public static readonly StyledProperty<Geometry?> IconDataProperty =
        AvaloniaProperty.Register<CategorySidebarItem, Geometry?>(nameof(IconData));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<CategorySidebarItem, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<CategorySidebarItem, string?>(nameof(Subtitle));

    public Geometry? IconData
    {
        get => GetValue(IconDataProperty);
        set => SetValue(IconDataProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }
}
