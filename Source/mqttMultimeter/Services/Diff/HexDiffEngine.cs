namespace mqttMultimeter.Services.Diff;

public sealed record HexDiffOutput(
    IReadOnlyList<HexDiffRow> Rows,
    int ChangedByteCount,
    int HunkCount,
    int LengthDelta);

/// <summary>
/// Byte-level offset-aligned 16-byte HEX diff engine for binary and raw MQTT payloads.
/// </summary>
public static class HexDiffEngine
{
    public const int BytesPerRow = 16;

    public static HexDiffOutput Compare(byte[] left, byte[] right, CancellationToken cancellationToken)
    {
        left ??= [];
        right ??= [];

        var maxLen = Math.Max(left.Length, right.Length);
        var lengthDelta = right.Length - left.Length;
        if (maxLen == 0)
        {
            return new HexDiffOutput([], 0, 0, 0);
        }

        var rowCount = (maxLen + BytesPerRow - 1) / BytesPerRow;
        var rows = new List<HexDiffRow>(rowCount);
        var changedBytes = 0;
        var hunkCount = 0;
        var inHunk = false;

        for (var rowIdx = 0; rowIdx < rowCount; rowIdx++)
        {
            if ((rowIdx & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var offset = rowIdx * BytesPerRow;
            var leftCells = new HexDiffByteCell[BytesPerRow];
            var rightCells = new HexDiffByteCell[BytesPerRow];
            var rowHasDiff = false;

            for (var col = 0; col < BytesPerRow; col++)
            {
                var idx = offset + col;
                var hasLeft = idx < left.Length;
                var hasRight = idx < right.Length;

                if (!hasLeft && !hasRight)
                {
                    leftCells[col] = new HexDiffByteCell(null, HexByteDiffKind.Empty);
                    rightCells[col] = new HexDiffByteCell(null, HexByteDiffKind.Empty);
                }
                else if (hasLeft && !hasRight)
                {
                    leftCells[col] = new HexDiffByteCell(left[idx], HexByteDiffKind.Removed);
                    rightCells[col] = new HexDiffByteCell(null, HexByteDiffKind.Empty);
                    rowHasDiff = true;
                    changedBytes++;
                }
                else if (!hasLeft && hasRight)
                {
                    leftCells[col] = new HexDiffByteCell(null, HexByteDiffKind.Empty);
                    rightCells[col] = new HexDiffByteCell(right[idx], HexByteDiffKind.Added);
                    rowHasDiff = true;
                    changedBytes++;
                }
                else if (left[idx] == right[idx])
                {
                    leftCells[col] = new HexDiffByteCell(left[idx], HexByteDiffKind.Unchanged);
                    rightCells[col] = new HexDiffByteCell(right[idx], HexByteDiffKind.Unchanged);
                }
                else
                {
                    leftCells[col] = new HexDiffByteCell(left[idx], HexByteDiffKind.Modified);
                    rightCells[col] = new HexDiffByteCell(right[idx], HexByteDiffKind.Modified);
                    rowHasDiff = true;
                    changedBytes++;
                }
            }

            var currentHunkIndex = -1;
            if (rowHasDiff)
            {
                if (!inHunk)
                {
                    hunkCount++;
                    inHunk = true;
                }

                currentHunkIndex = hunkCount - 1;
            }
            else
            {
                inHunk = false;
            }

            rows.Add(new HexDiffRow(offset, leftCells, rightCells, rowHasDiff, currentHunkIndex));
        }

        return new HexDiffOutput(rows, changedBytes, hunkCount, lengthDelta);
    }
}
