using mqttMultimeter.Common;
using mqttMultimeter.Services.Diff;
using ReactiveUI;

namespace mqttMultimeter.Controls.PayloadDiff;

public sealed class UnifiedDiffLineViewModel : BaseViewModel
{
    public UnifiedDiffLineViewModel(UnifiedDiffLine model)
    {
        Model = model;
    }

    public UnifiedDiffLine Model { get; }

    public DiffLineKind Kind => Model.Kind;

    public string LeftLineNumberText => Model.LeftLineNumber?.ToString() ?? string.Empty;

    public string RightLineNumberText => Model.RightLineNumber?.ToString() ?? string.Empty;

    public string Prefix => Model.Prefix;

    public string Text => Model.Text;

    public IReadOnlyList<DiffTextSegment> Segments => Model.Segments;

    public int HunkIndex => Model.HunkIndex;

    public int CollapsedGroupId => Model.CollapsedGroupId;

    public bool IsAdded => Kind == DiffLineKind.Added;

    public bool IsRemoved => Kind == DiffLineKind.Removed;

    public bool IsCollapsed => Kind == DiffLineKind.CollapsedContext;

    public bool IsActiveHunk
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}

public sealed class SideBySideDiffRowViewModel : BaseViewModel
{
    public SideBySideDiffRowViewModel(SideBySideDiffRow model)
    {
        Model = model;
    }

    public SideBySideDiffRow Model { get; }

    public DiffLineKind LeftKind => Model.LeftKind;

    public DiffLineKind RightKind => Model.RightKind;

    public string LeftLineNumberText => Model.LeftLineNumber?.ToString() ?? string.Empty;

    public string RightLineNumberText => Model.RightLineNumber?.ToString() ?? string.Empty;

    public string LeftText => Model.LeftText;

    public string RightText => Model.RightText;

    public IReadOnlyList<DiffTextSegment> LeftSegments => Model.LeftSegments;

    public IReadOnlyList<DiffTextSegment> RightSegments => Model.RightSegments;

    public int HunkIndex => Model.HunkIndex;

    public int CollapsedGroupId => Model.CollapsedGroupId;

    public bool IsCollapsed => Model.IsCollapsed;

    public bool IsLeftRemoved => LeftKind == DiffLineKind.Removed;

    public bool IsLeftEmpty => LeftKind == DiffLineKind.Empty;

    public bool IsRightAdded => RightKind == DiffLineKind.Added;

    public bool IsRightEmpty => RightKind == DiffLineKind.Empty;

    public bool IsActiveHunk
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}

public sealed class JsonDiffEntryViewModel : BaseViewModel
{
    public JsonDiffEntryViewModel(JsonDiffEntry model)
    {
        Model = model;
    }

    public JsonDiffEntry Model { get; }

    public JsonDiffEntryKind Kind => Model.Kind;

    public string KindSymbol => Model.KindSymbol;

    public string Path => Model.Path;

    public string PropertyName => Model.PropertyName;

    public string IgnoreRuleTarget => !string.IsNullOrEmpty(PropertyName) ? PropertyName : Path;

    public string LeftDisplay => Model.LeftDisplay;

    public string RightDisplay => Model.RightDisplay;

    public string? NumericDeltaDisplay => Model.NumericDeltaDisplay;

    public bool HasNumericDelta => Model.HasNumericDelta;

    public int HunkIndex => Model.HunkIndex;

    public bool IsAdded => Kind == JsonDiffEntryKind.Added;

    public bool IsRemoved => Kind == JsonDiffEntryKind.Removed;

    public bool IsModified => Kind == JsonDiffEntryKind.Modified;

    public bool IsActiveHunk
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}

public sealed class HexDiffRowViewModel : BaseViewModel
{
    public HexDiffRowViewModel(HexDiffRow model)
    {
        Model = model;
    }

    public HexDiffRow Model { get; }

    public string OffsetText => Model.OffsetText;

    public IReadOnlyList<HexDiffByteCell> LeftCells => Model.LeftCells;

    public IReadOnlyList<HexDiffByteCell> RightCells => Model.RightCells;

    public bool HasDifferences => Model.HasDifferences;

    public int HunkIndex => Model.HunkIndex;

    public bool IsActiveHunk
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
