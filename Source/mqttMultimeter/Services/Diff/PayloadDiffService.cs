using System.Text;

namespace mqttMultimeter.Services.Diff;

/// <summary>
/// Orchestrates asynchronous, cancellation-safe payload diffing across Semantic JSON,
/// Unified/Side-by-Side text (with intra-line highlights &amp; context collapsing), and Binary HEX.
/// </summary>
public static class PayloadDiffService
{
    public static Task<PayloadDiffResult> ComputeDiffAsync(
        PayloadDiffInput left,
        PayloadDiffInput right,
        PayloadDiffOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(options);

        return Task.Run(() => ComputeDiff(left, right, options, cancellationToken), cancellationToken);
    }

    public static PayloadDiffResult ComputeDiff(
        PayloadDiffInput left,
        PayloadDiffInput right,
        PayloadDiffOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(options);

        cancellationToken.ThrowIfCancellationRequested();

        var decodedLeft = PayloadDiffDecoder.Decode(
            left.Payload,
            left.Message,
            options.FormatName,
            options.UseBase64PreDecoding);

        var decodedRight = PayloadDiffDecoder.Decode(
            right.Payload,
            right.Message,
            options.FormatName,
            options.UseBase64PreDecoding);

        var warning = CombineWarnings(decodedLeft.Warning, decodedRight.Warning);
        var hexOutput = HexDiffEngine.Compare(decodedLeft.RawBytes, decodedRight.RawBytes, cancellationToken);

        var isBinary = decodedLeft.IsBinary || decodedRight.IsBinary ||
                       string.Equals(options.FormatName, "RAW", StringComparison.Ordinal);

        var leftText = decodedLeft.Text;
        var rightText = decodedRight.Text;
        IReadOnlyList<JsonDiffEntry> jsonChanges = [];
        var isJsonPair = false;
        var ignoredJsonCount = 0;

        if (!isBinary && (decodedLeft.IsJson || decodedRight.IsJson))
        {
            var jsonResult = SemanticJsonDiffEngine.Compare(
                leftText,
                rightText,
                options.IgnoredJsonFields,
                cancellationToken);

            if (jsonResult.IsValidJsonPair)
            {
                isJsonPair = true;
                jsonChanges = jsonResult.Changes;
                ignoredJsonCount = jsonResult.IgnoredFieldCount;

                if (options.SemanticJson)
                {
                    leftText = jsonResult.CanonicalLeftJson;
                    rightText = jsonResult.CanonicalRightJson;
                }
            }
        }

        IReadOnlyList<UnifiedDiffLine> unifiedLines = [];
        IReadOnlyList<SideBySideDiffRow> sideBySideRows = [];
        var addedLines = 0;
        var removedLines = 0;
        var textHunkCount = 0;

        if (!isBinary)
        {
            (unifiedLines, sideBySideRows, addedLines, removedLines, textHunkCount) =
                BuildTextViews(leftText, rightText, options, cancellationToken);
        }

        var jsonAdded = 0;
        var jsonRemoved = 0;
        var jsonModified = 0;
        foreach (var entry in jsonChanges)
        {
            switch (entry.Kind)
            {
                case JsonDiffEntryKind.Added:
                    jsonAdded++;
                    break;
                case JsonDiffEntryKind.Removed:
                    jsonRemoved++;
                    break;
                case JsonDiffEntryKind.Modified:
                    jsonModified++;
                    break;
            }
        }

        var isIdentical = isBinary
            ? hexOutput.ChangedByteCount == 0
            : (isJsonPair && options.SemanticJson
                ? jsonChanges.Count == 0
                : addedLines == 0 && removedLines == 0);

        var summary = new PayloadDiffSummary(
            IsIdentical: isIdentical,
            IsJson: isJsonPair,
            IsBinary: isBinary,
            LeftDetectedFormat: decodedLeft.DetectedFormat,
            RightDetectedFormat: decodedRight.DetectedFormat,
            AddedLines: addedLines,
            RemovedLines: removedLines,
            TextHunkCount: textHunkCount,
            JsonAddedCount: jsonAdded,
            JsonRemovedCount: jsonRemoved,
            JsonModifiedCount: jsonModified,
            IgnoredJsonFieldCount: ignoredJsonCount,
            HexChangedByteCount: hexOutput.ChangedByteCount,
            HexHunkCount: hexOutput.HunkCount,
            ByteLengthDelta: hexOutput.LengthDelta);

        return new PayloadDiffResult(
            summary,
            unifiedLines,
            sideBySideRows,
            jsonChanges,
            hexOutput.Rows,
            warning);
    }

    public static string FormatDiffForClipboard(
        PayloadDiffInput left,
        PayloadDiffInput right,
        PayloadDiffResult result,
        PayloadDiffViewMode activeMode)
    {
        var sb = new StringBuilder();

        if (activeMode == PayloadDiffViewMode.SemanticJson && result.Summary.IsJson)
        {
            sb.AppendLine($"# JSON Semantic Diff: {left.Label} -> {right.Label}");
            if (result.JsonChanges.Count == 0)
            {
                sb.AppendLine("(No semantic differences)");
                return sb.ToString();
            }

            foreach (var c in result.JsonChanges)
            {
                var delta = c.HasNumericDelta ? $" [{c.NumericDeltaDisplay}]" : string.Empty;
                sb.AppendLine(c.Kind switch
                {
                    JsonDiffEntryKind.Added => $"+ {c.Path}: {c.RightDisplay}",
                    JsonDiffEntryKind.Removed => $"- {c.Path}: {c.LeftDisplay}",
                    _ => $"~ {c.Path}: {c.LeftDisplay} -> {c.RightDisplay}{delta}"
                });
            }

            return sb.ToString();
        }

        if (activeMode == PayloadDiffViewMode.Hex || result.Summary.IsBinary)
        {
            sb.AppendLine($"# Binary HEX Diff: {left.Label} ({left.Payload.Length} B) -> {right.Label} ({right.Payload.Length} B)");
            sb.AppendLine($"# Changed bytes: {result.Summary.HexChangedByteCount}, Length delta: {result.Summary.ByteLengthDelta:+#;-#;0} B");
            foreach (var row in result.HexRows.Where(r => r.HasDifferences))
            {
                var leftHex = string.Join(" ", row.LeftCells.Select(c => c.HexText));
                var rightHex = string.Join(" ", row.RightCells.Select(c => c.HexText));
                sb.AppendLine($"{row.OffsetText}  L: {leftHex}");
                sb.AppendLine($"          R: {rightHex}");
            }

            return sb.ToString();
        }

        sb.AppendLine($"--- {left.Label}");
        sb.AppendLine($"+++ {right.Label}");
        foreach (var line in result.UnifiedLines)
        {
            if (line.Kind == DiffLineKind.CollapsedContext)
            {
                sb.AppendLine($"@@ ... {line.CollapsedLineCount} unchanged lines ... @@");
                continue;
            }

            sb.Append(line.Prefix);
            sb.AppendLine(line.Text);
        }

        return sb.ToString();
    }

    static (
        IReadOnlyList<UnifiedDiffLine> Unified,
        IReadOnlyList<SideBySideDiffRow> SideBySide,
        int Added,
        int Removed,
        int HunkCount) BuildTextViews(
        string leftText,
        string rightText,
        PayloadDiffOptions options,
        CancellationToken cancellationToken)
    {
        var leftLines = SplitLines(leftText);
        var rightLines = SplitLines(rightText);

        var ops = MyersLineDiff.ComputeEdits(leftLines, rightLines, StringComparer.Ordinal, cancellationToken);

        var rawUnified = new List<UnifiedDiffLine>(ops.Count);
        var rawSideBySide = new List<SideBySideDiffRow>(ops.Count);
        var added = 0;
        var removed = 0;
        var hunkIndex = -1;

        var i = 0;
        while (i < ops.Count)
        {
            if ((i & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (ops[i].Kind == EditOpKind.Equal)
            {
                var op = ops[i];
                var text = leftLines[op.LeftIndex];
                var seg = new[] { new DiffTextSegment(text, false) };
                rawUnified.Add(new UnifiedDiffLine(DiffLineKind.Unchanged, op.LeftIndex + 1, op.RightIndex + 1, text, seg));
                rawSideBySide.Add(new SideBySideDiffRow(
                    DiffLineKind.Unchanged, op.LeftIndex + 1, text, seg,
                    DiffLineKind.Unchanged, op.RightIndex + 1, text, seg));
                i++;
                continue;
            }

            // Collect a contiguous change block (deletes + inserts) as one hunk.
            hunkIndex++;
            var deletes = new List<int>();
            var inserts = new List<int>();
            while (i < ops.Count && ops[i].Kind != EditOpKind.Equal)
            {
                if (ops[i].Kind == EditOpKind.Delete)
                {
                    deletes.Add(ops[i].LeftIndex);
                    removed++;
                }
                else
                {
                    inserts.Add(ops[i].RightIndex);
                    added++;
                }

                i++;
            }

            var pairedCount = Math.Min(deletes.Count, inserts.Count);
            var maxBlockCount = Math.Max(deletes.Count, inserts.Count);

            // Precompute intra-line segments for paired modified lines.
            var leftInline = new IReadOnlyList<DiffTextSegment>[deletes.Count];
            var rightInline = new IReadOnlyList<DiffTextSegment>[inserts.Count];

            for (var p = 0; p < pairedCount; p++)
            {
                var (lSeg, rSeg) = MyersLineDiff.ComputeInlineSegments(
                    leftLines[deletes[p]],
                    rightLines[inserts[p]],
                    cancellationToken);
                leftInline[p] = lSeg;
                rightInline[p] = rSeg;
            }

            for (var d = pairedCount; d < deletes.Count; d++)
            {
                leftInline[d] = [new DiffTextSegment(leftLines[deletes[d]], false)];
            }

            for (var ins = pairedCount; ins < inserts.Count; ins++)
            {
                rightInline[ins] = [new DiffTextSegment(rightLines[inserts[ins]], false)];
            }

            // Unified emits deletions first, then insertions (standard git unified diff order).
            for (var d = 0; d < deletes.Count; d++)
            {
                var lineIdx = deletes[d];
                rawUnified.Add(new UnifiedDiffLine(
                    DiffLineKind.Removed,
                    lineIdx + 1,
                    null,
                    leftLines[lineIdx],
                    leftInline[d],
                    hunkIndex));
            }

            for (var ins = 0; ins < inserts.Count; ins++)
            {
                var lineIdx = inserts[ins];
                rawUnified.Add(new UnifiedDiffLine(
                    DiffLineKind.Added,
                    null,
                    lineIdx + 1,
                    rightLines[lineIdx],
                    rightInline[ins],
                    hunkIndex));
            }

            // Side-by-Side aligns deletions and insertions row-by-row with empty placeholders.
            for (var r = 0; r < maxBlockCount; r++)
            {
                var hasLeft = r < deletes.Count;
                var hasRight = r < inserts.Count;

                rawSideBySide.Add(new SideBySideDiffRow(
                    hasLeft ? DiffLineKind.Removed : DiffLineKind.Empty,
                    hasLeft ? deletes[r] + 1 : null,
                    hasLeft ? leftLines[deletes[r]] : string.Empty,
                    hasLeft ? leftInline[r] : [],
                    hasRight ? DiffLineKind.Added : DiffLineKind.Empty,
                    hasRight ? inserts[r] + 1 : null,
                    hasRight ? rightLines[inserts[r]] : string.Empty,
                    hasRight ? rightInline[r] : [],
                    hunkIndex));
            }
        }

        var hunkCount = hunkIndex + 1;

        if (!options.CollapseUnchanged || hunkCount == 0)
        {
            return (rawUnified, rawSideBySide, added, removed, hunkCount);
        }

        var context = Math.Max(0, options.ContextLines);
        var expanded = options.ExpandedCollapsedGroups;

        var collapsedUnified = CollapseUnchangedUnified(rawUnified, context, expanded);
        var collapsedSideBySide = CollapseUnchangedSideBySide(rawSideBySide, context, expanded);

        return (collapsedUnified, collapsedSideBySide, added, removed, hunkCount);
    }

    static List<UnifiedDiffLine> CollapseUnchangedUnified(
        List<UnifiedDiffLine> lines,
        int context,
        IReadOnlySet<int>? expandedGroups)
    {
        var keep = ComputeContextKeepMask(lines.Count, i => lines[i].Kind != DiffLineKind.Unchanged, context);
        var result = new List<UnifiedDiffLine>(lines.Count);
        var groupId = 0;

        var i = 0;
        while (i < lines.Count)
        {
            if (keep[i])
            {
                result.Add(lines[i]);
                i++;
                continue;
            }

            var start = i;
            while (i < lines.Count && !keep[i])
            {
                i++;
            }

            var hiddenCount = i - start;
            if (hiddenCount <= 1 || (expandedGroups is not null && expandedGroups.Contains(groupId)))
            {
                for (var k = start; k < i; k++)
                {
                    result.Add(lines[k]);
                }
            }
            else
            {
                result.Add(new UnifiedDiffLine(
                    DiffLineKind.CollapsedContext,
                    null,
                    null,
                    $"Expand {hiddenCount} unchanged lines",
                    [new DiffTextSegment($"Expand {hiddenCount} unchanged lines", false)],
                    HunkIndex: -1,
                    CollapsedGroupId: groupId,
                    CollapsedLineCount: hiddenCount));
            }

            groupId++;
        }

        return result;
    }

    static List<SideBySideDiffRow> CollapseUnchangedSideBySide(
        List<SideBySideDiffRow> rows,
        int context,
        IReadOnlySet<int>? expandedGroups)
    {
        var keep = ComputeContextKeepMask(
            rows.Count,
            i => rows[i].LeftKind != DiffLineKind.Unchanged || rows[i].RightKind != DiffLineKind.Unchanged,
            context);

        var result = new List<SideBySideDiffRow>(rows.Count);
        var groupId = 0;

        var i = 0;
        while (i < rows.Count)
        {
            if (keep[i])
            {
                result.Add(rows[i]);
                i++;
                continue;
            }

            var start = i;
            while (i < rows.Count && !keep[i])
            {
                i++;
            }

            var hiddenCount = i - start;
            if (hiddenCount <= 1 || (expandedGroups is not null && expandedGroups.Contains(groupId)))
            {
                for (var k = start; k < i; k++)
                {
                    result.Add(rows[k]);
                }
            }
            else
            {
                var label = $"Expand {hiddenCount} unchanged lines";
                var seg = new[] { new DiffTextSegment(label, false) };
                result.Add(new SideBySideDiffRow(
                    DiffLineKind.CollapsedContext,
                    null,
                    label,
                    seg,
                    DiffLineKind.CollapsedContext,
                    null,
                    string.Empty,
                    [],
                    HunkIndex: -1,
                    CollapsedGroupId: groupId,
                    CollapsedLineCount: hiddenCount));
            }

            groupId++;
        }

        return result;
    }

    static bool[] ComputeContextKeepMask(int count, Func<int, bool> isChanged, int context)
    {
        var keep = new bool[count];
        for (var i = 0; i < count; i++)
        {
            if (!isChanged(i))
            {
                continue;
            }

            var from = Math.Max(0, i - context);
            var to = Math.Min(count - 1, i + context);
            for (var k = from; k <= to; k++)
            {
                keep[k] = true;
            }
        }

        return keep;
    }

    static string[] SplitLines(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Split('\n');
    }

    static string? CombineWarnings(string? left, string? right)
    {
        if (string.IsNullOrEmpty(left))
        {
            return right;
        }

        if (string.IsNullOrEmpty(right))
        {
            return left;
        }

        return string.Equals(left, right, StringComparison.Ordinal) ? left : $"{left} | {right}";
    }
}
