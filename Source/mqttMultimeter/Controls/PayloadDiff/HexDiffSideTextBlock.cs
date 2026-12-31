using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using mqttMultimeter.Services.Diff;

namespace mqttMultimeter.Controls.PayloadDiff;

/// <summary>
/// Renders one side (16 bytes HEX + ASCII) of a binary HEX diff row with byte-level highlighting.
/// </summary>
public sealed class HexDiffSideTextBlock : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<HexDiffByteCell>?> CellsProperty =
        AvaloniaProperty.Register<HexDiffSideTextBlock, IReadOnlyList<HexDiffByteCell>?>(nameof(Cells));

    static HexDiffSideTextBlock()
    {
        CellsProperty.Changed.AddClassHandler<HexDiffSideTextBlock>((tb, _) => tb.RebuildInlines());
    }

    public IReadOnlyList<HexDiffByteCell>? Cells
    {
        get => GetValue(CellsProperty);
        set => SetValue(CellsProperty, value);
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

        var cells = Cells;
        if (cells is null || cells.Count == 0)
        {
            return;
        }

        var modifiedBg = ResolveBrush("DiffModifiedInlineBackgroundBrush");
        var addedBg = ResolveBrush("DiffAddedInlineBackgroundBrush");
        var removedBg = ResolveBrush("DiffRemovedInlineBackgroundBrush");
        var subtleFg = ResolveBrush("AppSubtleForegroundBrush");

        // Hex columns (grouped 8 + 8)
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                inlines.Add(new Run(i == 8 ? "  " : " "));
            }

            var cell = cells[i];
            var run = new Run(cell.HexText);
            ApplyCellStyle(run, cell.Kind, modifiedBg, addedBg, removedBg);
            inlines.Add(run);
        }

        inlines.Add(new Run("  │  ") { Foreground = subtleFg });

        // ASCII columns
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var run = new Run(cell.AsciiChar.ToString());
            ApplyCellStyle(run, cell.Kind, modifiedBg, addedBg, removedBg);
            inlines.Add(run);
        }
    }

    static void ApplyCellStyle(
        Run run,
        HexByteDiffKind kind,
        IBrush? modifiedBg,
        IBrush? addedBg,
        IBrush? removedBg)
    {
        switch (kind)
        {
            case HexByteDiffKind.Modified:
                run.Background = modifiedBg;
                run.FontWeight = FontWeight.SemiBold;
                break;
            case HexByteDiffKind.Added:
                run.Background = addedBg;
                run.FontWeight = FontWeight.SemiBold;
                break;
            case HexByteDiffKind.Removed:
                run.Background = removedBg;
                run.FontWeight = FontWeight.SemiBold;
                break;
        }
    }

    IBrush? ResolveBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var resource) && resource is IBrush brush
            ? brush
            : null;
}
