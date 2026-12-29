using MQTTnet;

namespace mqttMultimeter.Services.Diff;

public enum PayloadDiffViewMode
{
    SemanticJson,
    SideBySide,
    Unified,
    Hex
}

public enum DiffLineKind
{
    Unchanged,
    Added,
    Removed,
    Modified,
    Empty,
    CollapsedContext
}

public enum JsonDiffEntryKind
{
    Added,
    Removed,
    Modified
}

public enum HexByteDiffKind
{
    Unchanged,
    Modified,
    Added,
    Removed,
    Empty
}

public sealed record PayloadDiffInput(
    string Topic,
    DateTime Timestamp,
    byte[] Payload,
    string Label,
    MqttApplicationMessage? Message = null,
    bool Retain = false);

public sealed record PayloadDiffOptions(
    string FormatName = "Auto",
    bool UseBase64PreDecoding = false,
    bool SemanticJson = true,
    bool CollapseUnchanged = true,
    int ContextLines = 3,
    IReadOnlyList<string>? IgnoredJsonFields = null,
    IReadOnlySet<int>? ExpandedCollapsedGroups = null);

public sealed record DiffTextSegment(string Text, bool IsHighlighted);

public sealed record UnifiedDiffLine(
    DiffLineKind Kind,
    int? LeftLineNumber,
    int? RightLineNumber,
    string Text,
    IReadOnlyList<DiffTextSegment> Segments,
    int HunkIndex = -1,
    int CollapsedGroupId = -1,
    int CollapsedLineCount = 0)
{
    public string Prefix => Kind switch
    {
        DiffLineKind.Added => "+",
        DiffLineKind.Removed => "-",
        DiffLineKind.CollapsedContext => "⋯",
        _ => " "
    };
}

public sealed record SideBySideDiffRow(
    DiffLineKind LeftKind,
    int? LeftLineNumber,
    string LeftText,
    IReadOnlyList<DiffTextSegment> LeftSegments,
    DiffLineKind RightKind,
    int? RightLineNumber,
    string RightText,
    IReadOnlyList<DiffTextSegment> RightSegments,
    int HunkIndex = -1,
    int CollapsedGroupId = -1,
    int CollapsedLineCount = 0)
{
    public bool IsCollapsed => LeftKind == DiffLineKind.CollapsedContext;
}

public sealed record JsonDiffEntry(
    JsonDiffEntryKind Kind,
    string Path,
    string PropertyName,
    string LeftDisplay,
    string RightDisplay,
    string? NumericDeltaDisplay,
    int HunkIndex)
{
    public string KindSymbol => Kind switch
    {
        JsonDiffEntryKind.Added => "+",
        JsonDiffEntryKind.Removed => "-",
        _ => "~"
    };

    public bool HasNumericDelta => !string.IsNullOrEmpty(NumericDeltaDisplay);
}

public sealed record HexDiffByteCell(
    byte? Value,
    HexByteDiffKind Kind)
{
    public string HexText => Value.HasValue ? Value.Value.ToString("X2") : "  ";

    public char AsciiChar => Value.HasValue
        ? (Value.Value is >= 0x20 and <= 0x7E ? (char)Value.Value : '.')
        : ' ';
}

public sealed record HexDiffRow(
    int Offset,
    IReadOnlyList<HexDiffByteCell> LeftCells,
    IReadOnlyList<HexDiffByteCell> RightCells,
    bool HasDifferences,
    int HunkIndex = -1)
{
    public string OffsetText => Offset.ToString("X8");
}

public sealed record PayloadDiffSummary(
    bool IsIdentical,
    bool IsJson,
    bool IsBinary,
    string LeftDetectedFormat,
    string RightDetectedFormat,
    int AddedLines,
    int RemovedLines,
    int TextHunkCount,
    int JsonAddedCount,
    int JsonRemovedCount,
    int JsonModifiedCount,
    int IgnoredJsonFieldCount,
    int HexChangedByteCount,
    int HexHunkCount,
    int ByteLengthDelta);

public sealed record PayloadDiffResult(
    PayloadDiffSummary Summary,
    IReadOnlyList<UnifiedDiffLine> UnifiedLines,
    IReadOnlyList<SideBySideDiffRow> SideBySideRows,
    IReadOnlyList<JsonDiffEntry> JsonChanges,
    IReadOnlyList<HexDiffRow> HexRows,
    string? DecodeWarning = null);
