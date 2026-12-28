using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using mqttMultimeter.Common;

namespace mqttMultimeter.Controls;

public sealed class PageSidebarItemCard : TemplatedControl
{
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<PageSidebarItemCard, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PageSidebarItemCard, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<PageSidebarItemCard, string?>(nameof(Subtitle));

    public static readonly StyledProperty<IPageItemsList?> ItemsListProperty =
        AvaloniaProperty.Register<PageSidebarItemCard, IPageItemsList?>(nameof(ItemsList));

    public static readonly StyledProperty<object?> ItemProperty =
        AvaloniaProperty.Register<PageSidebarItemCard, object?>(nameof(Item));

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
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

    public IPageItemsList? ItemsList
    {
        get => GetValue(ItemsListProperty);
        set => SetValue(ItemsListProperty, value);
    }

    public object? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }
}
