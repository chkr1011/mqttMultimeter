namespace mqttMultimeter.Services.Diff;

internal enum EditOpKind
{
    Equal,
    Delete,
    Insert
}

internal readonly record struct EditOp(EditOpKind Kind, int LeftIndex, int RightIndex);

/// <summary>
/// Lightweight, cancellation-aware Myers O(ND) diff for lines and intra-line tokens,
/// with graceful fallback on very large or heavily divergent inputs.
/// </summary>
public static class MyersLineDiff
{
    const int MaxMyersEditDistance = 4096;
    const int MaxInlineTokenCount = 512;

    internal static List<EditOp> ComputeEdits<T>(
        IReadOnlyList<T> left,
        IReadOnlyList<T> right,
        IEqualityComparer<T> comparer,
        CancellationToken cancellationToken)
    {
        var n = left.Count;
        var m = right.Count;

        // Trim common prefix and suffix first to keep the Myers core tiny on typical MQTT updates.
        var prefix = 0;
        while (prefix < n && prefix < m && comparer.Equals(left[prefix], right[prefix]))
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < n - prefix && suffix < m - prefix &&
               comparer.Equals(left[n - 1 - suffix], right[m - 1 - suffix]))
        {
            suffix++;
        }

        var result = new List<EditOp>(Math.Max(n, m));
        for (var i = 0; i < prefix; i++)
        {
            result.Add(new EditOp(EditOpKind.Equal, i, i));
        }

        var midN = n - prefix - suffix;
        var midM = m - prefix - suffix;

        if (midN == 0)
        {
            for (var j = 0; j < midM; j++)
            {
                result.Add(new EditOp(EditOpKind.Insert, -1, prefix + j));
            }
        }
        else if (midM == 0)
        {
            for (var i = 0; i < midN; i++)
            {
                result.Add(new EditOp(EditOpKind.Delete, prefix + i, -1));
            }
        }
        else
        {
            var midOps = ComputeMyersCore(left, prefix, midN, right, prefix, midM, comparer, cancellationToken);
            result.AddRange(midOps);
        }

        for (var s = 0; s < suffix; s++)
        {
            result.Add(new EditOp(EditOpKind.Equal, n - suffix + s, m - suffix + s));
        }

        return result;
    }

    static List<EditOp> ComputeMyersCore<T>(
        IReadOnlyList<T> left,
        int leftOffset,
        int n,
        IReadOnlyList<T> right,
        int rightOffset,
        int m,
        IEqualityComparer<T> comparer,
        CancellationToken cancellationToken)
    {
        var maxD = Math.Min(n + m, MaxMyersEditDistance);
        var vOffset = maxD;
        var v = new int[2 * maxD + 1];
        var trace = new List<int[]>(Math.Min(maxD + 1, 256));

        for (var d = 0; d <= maxD; d++)
        {
            if ((d & 31) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var snapshot = new int[2 * d + 1];
            for (var k = -d; k <= d; k += 2)
            {
                int x;
                if (k == -d || (k != d && v[vOffset + k - 1] < v[vOffset + k + 1]))
                {
                    x = v[vOffset + k + 1];
                }
                else
                {
                    x = v[vOffset + k - 1] + 1;
                }

                var y = x - k;
                while (x < n && y < m && comparer.Equals(left[leftOffset + x], right[rightOffset + y]))
                {
                    x++;
                    y++;
                }

                v[vOffset + k] = x;
                snapshot[k + d] = x;

                if (x >= n && y >= m)
                {
                    trace.Add(snapshot);
                    return Backtrack(trace, leftOffset, n, rightOffset, m);
                }
            }

            trace.Add(snapshot);
        }

        // Fallback for extremely divergent large payloads: pair deletions and insertions linearly.
        var fallback = new List<EditOp>(n + m);
        for (var i = 0; i < n; i++)
        {
            fallback.Add(new EditOp(EditOpKind.Delete, leftOffset + i, -1));
        }

        for (var j = 0; j < m; j++)
        {
            fallback.Add(new EditOp(EditOpKind.Insert, -1, rightOffset + j));
        }

        return fallback;
    }

    static List<EditOp> Backtrack(List<int[]> trace, int leftOffset, int n, int rightOffset, int m)
    {
        var ops = new List<EditOp>(n + m);
        var x = n;
        var y = m;

        for (var d = trace.Count - 1; d > 0; d--)
        {
            var prevV = trace[d - 1];
            var prevD = d - 1;
            var k = x - y;

            int prevK;
            if (k == -d || (k != d && prevV[k - 1 + prevD] < prevV[k + 1 + prevD]))
            {
                prevK = k + 1;
            }
            else
            {
                prevK = k - 1;
            }

            var prevX = prevV[prevK + prevD];
            var prevY = prevX - prevK;

            while (x > prevX && y > prevY)
            {
                x--;
                y--;
                ops.Add(new EditOp(EditOpKind.Equal, leftOffset + x, rightOffset + y));
            }

            if (x == prevX)
            {
                y--;
                ops.Add(new EditOp(EditOpKind.Insert, -1, rightOffset + y));
            }
            else
            {
                x--;
                ops.Add(new EditOp(EditOpKind.Delete, leftOffset + x, -1));
            }
        }

        while (x > 0 && y > 0)
        {
            x--;
            y--;
            ops.Add(new EditOp(EditOpKind.Equal, leftOffset + x, rightOffset + y));
        }

        ops.Reverse();
        return ops;
    }

    public static (IReadOnlyList<DiffTextSegment> LeftSegments, IReadOnlyList<DiffTextSegment> RightSegments)
        ComputeInlineSegments(string leftLine, string rightLine, CancellationToken cancellationToken)
    {
        if (string.Equals(leftLine, rightLine, StringComparison.Ordinal))
        {
            var unchanged = new[] { new DiffTextSegment(leftLine, false) };
            return (unchanged, unchanged);
        }

        if (leftLine.Length == 0)
        {
            return ([], [new DiffTextSegment(rightLine, true)]);
        }

        if (rightLine.Length == 0)
        {
            return ([new DiffTextSegment(leftLine, true)], []);
        }

        var leftTokens = TokenizeLine(leftLine);
        var rightTokens = TokenizeLine(rightLine);

        if (leftTokens.Count > MaxInlineTokenCount || rightTokens.Count > MaxInlineTokenCount)
        {
            return ComputePrefixSuffixFallback(leftLine, rightLine);
        }

        var ops = ComputeEdits(leftTokens, rightTokens, StringComparer.Ordinal, cancellationToken);
        var leftSegments = new List<DiffTextSegment>();
        var rightSegments = new List<DiffTextSegment>();

        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case EditOpKind.Equal:
                    AppendSegment(leftSegments, leftTokens[op.LeftIndex], false);
                    AppendSegment(rightSegments, rightTokens[op.RightIndex], false);
                    break;
                case EditOpKind.Delete:
                    AppendSegment(leftSegments, leftTokens[op.LeftIndex], true);
                    break;
                case EditOpKind.Insert:
                    AppendSegment(rightSegments, rightTokens[op.RightIndex], true);
                    break;
            }
        }

        return (leftSegments, rightSegments);
    }

    static (IReadOnlyList<DiffTextSegment>, IReadOnlyList<DiffTextSegment>) ComputePrefixSuffixFallback(
        string left,
        string right)
    {
        var prefix = 0;
        var minLen = Math.Min(left.Length, right.Length);
        while (prefix < minLen && left[prefix] == right[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < left.Length - prefix && suffix < right.Length - prefix &&
               left[left.Length - 1 - suffix] == right[right.Length - 1 - suffix])
        {
            suffix++;
        }

        var leftSegs = new List<DiffTextSegment>(3);
        var rightSegs = new List<DiffTextSegment>(3);

        if (prefix > 0)
        {
            leftSegs.Add(new DiffTextSegment(left[..prefix], false));
            rightSegs.Add(new DiffTextSegment(right[..prefix], false));
        }

        if (left.Length - prefix - suffix > 0)
        {
            leftSegs.Add(new DiffTextSegment(left.Substring(prefix, left.Length - prefix - suffix), true));
        }

        if (right.Length - prefix - suffix > 0)
        {
            rightSegs.Add(new DiffTextSegment(right.Substring(prefix, right.Length - prefix - suffix), true));
        }

        if (suffix > 0)
        {
            leftSegs.Add(new DiffTextSegment(left[^suffix..], false));
            rightSegs.Add(new DiffTextSegment(right[^suffix..], false));
        }

        return (leftSegs, rightSegs);
    }

    static List<string> TokenizeLine(string line)
    {
        var tokens = new List<string>(Math.Min(line.Length, 64));
        var i = 0;
        while (i < line.Length)
        {
            var start = i;
            var ch = line[i];

            if (char.IsWhiteSpace(ch))
            {
                while (i < line.Length && char.IsWhiteSpace(line[i]))
                {
                    i++;
                }
            }
            else if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' || ch == '.')
            {
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_' || line[i] == '-' || line[i] == '.'))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }

            tokens.Add(line[start..i]);
        }

        return tokens;
    }

    static void AppendSegment(List<DiffTextSegment> list, string text, bool isHighlighted)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (list.Count > 0 && list[^1].IsHighlighted == isHighlighted)
        {
            list[^1] = new DiffTextSegment(list[^1].Text + text, isHighlighted);
        }
        else
        {
            list.Add(new DiffTextSegment(text, isHighlighted));
        }
    }
}
