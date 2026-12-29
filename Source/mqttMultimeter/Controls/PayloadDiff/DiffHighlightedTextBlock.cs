using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using mqttMultimeter.Services.Diff;

namespace mqttMultimeter.Controls.PayloadDiff;

/// <summary>
/// Renders a diff text line with intra-line word/token highlighting that adapts to Light/Dark themes.
/// </summary>
public sealed class DiffHighlightedTextBlock : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<DiffTextSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<DiffHighlightedTextBlock, IReadOnlyList<DiffTextSegment>?>(nameof(Segments));

    public static readonly StyledProperty<DiffLineKind> LineKindProperty =
        AvaloniaProperty.Register<DiffHighlightedTextBlock, DiffLineKind>(nameof(LineKind), DiffLineKind.Unchanged);

    static DiffHighlightedTextBlock()
    {
        SegmentsProperty.Changed.AddClassHandler<DiffHighlightedTextBlock>((tb, _) => tb.RebuildInlines());
        LineKindProperty.Changed.AddClassHandler<DiffHighlightedTextBlock>((tb, _) => tb.RebuildInlines());
    }

    public IReadOnlyList<DiffTextSegment>? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public DiffLineKind LineKind
    {
        get => GetValue(LineKindProperty);
        set => SetValue(LineKindProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        RebuildInlines();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => RebuildInlines();

    void RebuildInlines()
    {
        var inlines = Inlines;
        if (inlines is null)
        {
            return;
        }

        inlines.Clear();

        var segments = Segments;
        if (segments is null || segments.Count == 0)
        {
            return;
        }

        var highlightBrush = ResolveHighlightBrush(LineKind);

        foreach (var segment in segments)
        {
            var run = new Run(segment.Text);
            if (segment.IsHighlighted && highlightBrush is not null)
            {
                run.Background = highlightBrush;
                run.FontWeight = FontWeight.SemiBold;
            }

            inlines.Add(run);
        }
    }

    IBrush? ResolveHighlightBrush(DiffLineKind kind)
    {
        var key = kind switch
        {
            DiffLineKind.Added => "DiffAddedInlineBackgroundBrush",
            DiffLineKind.Removed => "DiffRemovedInlineBackgroundBrush",
            DiffLineKind.Modified => "DiffModifiedInlineBackgroundBrush",
            _ => null
        };

        if (key is not null && this.TryFindResource(key, ActualThemeVariant, out var resource) && resource is IBrush brush)
        {
            return brush;
        }

        return null;
    }
}
