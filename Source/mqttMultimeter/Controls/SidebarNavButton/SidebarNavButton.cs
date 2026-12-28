using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Media;

namespace mqttMultimeter.Controls;

[PseudoClasses(":active", ":expanded")]
public sealed class SidebarNavButton : Button
{
    public static readonly StyledProperty<Geometry?> IconDataProperty =
        AvaloniaProperty.Register<SidebarNavButton, Geometry?>(nameof(IconData));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<SidebarNavButton, string?>(nameof(Label));

    public static readonly StyledProperty<string?> ToolTipTextProperty =
        AvaloniaProperty.Register<SidebarNavButton, string?>(nameof(ToolTipText));

    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<SidebarNavButton, bool>(nameof(IsExpanded));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<SidebarNavButton, bool>(nameof(IsActive));

    public static readonly StyledProperty<bool> ShowStatusDotProperty =
        AvaloniaProperty.Register<SidebarNavButton, bool>(nameof(ShowStatusDot));

    public static readonly StyledProperty<IBrush?> StatusDotBrushProperty =
        AvaloniaProperty.Register<SidebarNavButton, IBrush?>(nameof(StatusDotBrush));

    static SidebarNavButton()
    {
        IsActiveProperty.Changed.AddClassHandler<SidebarNavButton>((x, _) =>
            x.PseudoClasses.Set(":active", x.IsActive));

        IsExpandedProperty.Changed.AddClassHandler<SidebarNavButton>((x, _) =>
        {
            x.PseudoClasses.Set(":expanded", x.IsExpanded);
            x.UpdateToolTip();
        });

        LabelProperty.Changed.AddClassHandler<SidebarNavButton>((x, _) => x.UpdateToolTip());
        ToolTipTextProperty.Changed.AddClassHandler<SidebarNavButton>((x, _) => x.UpdateToolTip());
    }

    public Geometry? IconData
    {
        get => GetValue(IconDataProperty);
        set => SetValue(IconDataProperty, value);
    }

    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? ToolTipText
    {
        get => GetValue(ToolTipTextProperty);
        set => SetValue(ToolTipTextProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public bool ShowStatusDot
    {
        get => GetValue(ShowStatusDotProperty);
        set => SetValue(ShowStatusDotProperty, value);
    }

    public IBrush? StatusDotBrush
    {
        get => GetValue(StatusDotBrushProperty);
        set => SetValue(StatusDotBrushProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(SidebarNavButton);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        PseudoClasses.Set(":active", IsActive);
        PseudoClasses.Set(":expanded", IsExpanded);
        UpdateToolTip();
    }

    void UpdateToolTip()
    {
        var effectiveTip = string.IsNullOrWhiteSpace(ToolTipText) ? Label : ToolTipText;
        if (IsExpanded && string.Equals(effectiveTip, Label, StringComparison.Ordinal))
        {
            ToolTip.SetTip(this, null);
        }
        else
        {
            ToolTip.SetTip(this, effectiveTip);
        }
    }
}
