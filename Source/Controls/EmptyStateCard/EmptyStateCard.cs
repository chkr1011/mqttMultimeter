using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace mqttMultimeter.Controls;

public sealed class EmptyStateCard : TemplatedControl
{
    public static readonly StyledProperty<Geometry?> IconDataProperty =
        AvaloniaProperty.Register<EmptyStateCard, Geometry?>(nameof(IconData));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<EmptyStateCard, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<EmptyStateCard, string?>(nameof(Description));

    public static readonly StyledProperty<object?> ActionContentProperty =
        AvaloniaProperty.Register<EmptyStateCard, object?>(nameof(ActionContent));

    public static readonly StyledProperty<bool> HasActionContentProperty =
        AvaloniaProperty.Register<EmptyStateCard, bool>(nameof(HasActionContent));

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

    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public object? ActionContent
    {
        get => GetValue(ActionContentProperty);
        set => SetValue(ActionContentProperty, value);
    }

    public bool HasActionContent
    {
        get => GetValue(HasActionContentProperty);
        private set => SetValue(HasActionContentProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ActionContentProperty)
        {
            HasActionContent = change.NewValue is not null;
        }
    }
}
