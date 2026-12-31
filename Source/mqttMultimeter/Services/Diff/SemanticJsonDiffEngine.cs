using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace mqttMultimeter.Services.Diff;

public sealed record SemanticJsonDiffOutput(
    bool IsValidJsonPair,
    string CanonicalLeftJson,
    string CanonicalRightJson,
    IReadOnlyList<JsonDiffEntry> Changes,
    int IgnoredFieldCount);

/// <summary>
/// Performs structural, key-order-insensitive JSON diffing with support for
/// ignoring volatile field names or dotted/JSONPath expressions.
/// </summary>
public static class SemanticJsonDiffEngine
{
    static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static SemanticJsonDiffOutput Compare(
        string leftText,
        string rightText,
        IReadOnlyList<string>? ignoredFields,
        CancellationToken cancellationToken)
    {
        if (!TryParseJsonNode(leftText, out var leftRoot) || !TryParseJsonNode(rightText, out var rightRoot))
        {
            return new SemanticJsonDiffOutput(false, leftText, rightText, [], 0);
        }

        var normalizedRules = NormalizeIgnoredRules(ignoredFields);
        var ignoredCount = 0;

        var leftNormalized = CanonicalizeNode(leftRoot, "$", normalizedRules, ref ignoredCount, cancellationToken);
        var rightIgnored = 0;
        var rightNormalized = CanonicalizeNode(rightRoot, "$", normalizedRules, ref rightIgnored, cancellationToken);

        // Count unique ignored occurrences conservatively (max of left/right when same fields stripped from both).
        var totalIgnored = Math.Max(ignoredCount, rightIgnored);

        var changes = new List<JsonDiffEntry>();
        CompareNodes(leftNormalized, rightNormalized, "$", string.Empty, changes, cancellationToken);

        var canonicalLeft = SerializeIndented(leftNormalized);
        var canonicalRight = SerializeIndented(rightNormalized);

        return new SemanticJsonDiffOutput(true, canonicalLeft, canonicalRight, changes, totalIgnored);
    }

    public static bool IsIgnored(string propertyName, string fullPath, IReadOnlyList<string> normalizedRules)
    {
        if (normalizedRules.Count == 0)
        {
            return false;
        }

        var dotPath = StripRootPrefix(fullPath);
        var wildcardPath = NormalizeArrayIndicesToWildcard(dotPath);

        foreach (var rule in normalizedRules)
        {
            if (rule.Contains('.') || rule.Contains('['))
            {
                if (string.Equals(dotPath, rule, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(wildcardPath, rule, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (string.Equals(propertyName, rule, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    static List<string> NormalizeIgnoredRules(IReadOnlyList<string>? ignoredFields)
    {
        if (ignoredFields is null || ignoredFields.Count == 0)
        {
            return [];
        }

        var rules = new List<string>(ignoredFields.Count);
        foreach (var raw in ignoredFields)
        {
            var trimmed = raw?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (trimmed.StartsWith("$.", StringComparison.Ordinal))
            {
                trimmed = trimmed[2..];
            }
            else if (trimmed.StartsWith('$'))
            {
                trimmed = trimmed[1..];
            }

            if (trimmed.Length > 0)
            {
                rules.Add(trimmed);
            }
        }

        return rules;
    }

    static bool TryParseJsonNode(string text, out JsonNode? node)
    {
        node = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed[0] is not '{' and not '[')
        {
            return false;
        }

        try
        {
            node = JsonNode.Parse(trimmed);
            return node is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static JsonNode? CanonicalizeNode(
        JsonNode? node,
        string path,
        List<string> ignoredRules,
        ref int ignoredCount,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (node is null)
        {
            return null;
        }

        if (node is JsonObject obj)
        {
            var sorted = new JsonObject();
            var orderedKeys = obj.Select(kvp => kvp.Key)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();

            foreach (var key in orderedKeys)
            {
                var childPath = AppendPropertyPath(path, key);
                if (IsIgnored(key, childPath, ignoredRules))
                {
                    ignoredCount++;
                    continue;
                }

                sorted[key] = CanonicalizeNode(obj[key], childPath, ignoredRules, ref ignoredCount, cancellationToken);
            }

            return sorted;
        }

        if (node is JsonArray arr)
        {
            var clone = new JsonArray();
            for (var i = 0; i < arr.Count; i++)
            {
                var childPath = $"{path}[{i}]";
                clone.Add(CanonicalizeNode(arr[i], childPath, ignoredRules, ref ignoredCount, cancellationToken));
            }

            return clone;
        }

        return node.DeepClone();
    }

    static void CompareNodes(
        JsonNode? left,
        JsonNode? right,
        string path,
        string propertyName,
        List<JsonDiffEntry> changes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (left is null && right is null)
        {
            return;
        }

        if (left is null)
        {
            changes.Add(new JsonDiffEntry(
                JsonDiffEntryKind.Added,
                StripRootPrefixOrDollar(path),
                propertyName,
                string.Empty,
                FormatNodeCompact(right),
                null,
                changes.Count));
            return;
        }

        if (right is null)
        {
            changes.Add(new JsonDiffEntry(
                JsonDiffEntryKind.Removed,
                StripRootPrefixOrDollar(path),
                propertyName,
                FormatNodeCompact(left),
                string.Empty,
                null,
                changes.Count));
            return;
        }

        if (left is JsonObject leftObj && right is JsonObject rightObj)
        {
            var allKeys = leftObj.Select(kvp => kvp.Key)
                .Union(rightObj.Select(kvp => kvp.Key), StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal);

            foreach (var key in allKeys)
            {
                var childPath = AppendPropertyPath(path, key);
                var hasLeft = leftObj.TryGetPropertyValue(key, out var leftVal);
                var hasRight = rightObj.TryGetPropertyValue(key, out var rightVal);

                if (hasLeft && !hasRight)
                {
                    changes.Add(new JsonDiffEntry(
                        JsonDiffEntryKind.Removed,
                        StripRootPrefixOrDollar(childPath),
                        key,
                        FormatNodeCompact(leftVal),
                        string.Empty,
                        null,
                        changes.Count));
                }
                else if (!hasLeft && hasRight)
                {
                    changes.Add(new JsonDiffEntry(
                        JsonDiffEntryKind.Added,
                        StripRootPrefixOrDollar(childPath),
                        key,
                        string.Empty,
                        FormatNodeCompact(rightVal),
                        null,
                        changes.Count));
                }
                else
                {
                    CompareNodes(leftVal, rightVal, childPath, key, changes, cancellationToken);
                }
            }

            return;
        }

        if (left is JsonArray leftArr && right is JsonArray rightArr)
        {
            var maxCount = Math.Max(leftArr.Count, rightArr.Count);
            for (var i = 0; i < maxCount; i++)
            {
                var childPath = $"{path}[{i}]";
                if (i >= leftArr.Count)
                {
                    changes.Add(new JsonDiffEntry(
                        JsonDiffEntryKind.Added,
                        StripRootPrefixOrDollar(childPath),
                        propertyName,
                        string.Empty,
                        FormatNodeCompact(rightArr[i]),
                        null,
                        changes.Count));
                }
                else if (i >= rightArr.Count)
                {
                    changes.Add(new JsonDiffEntry(
                        JsonDiffEntryKind.Removed,
                        StripRootPrefixOrDollar(childPath),
                        propertyName,
                        FormatNodeCompact(leftArr[i]),
                        string.Empty,
                        null,
                        changes.Count));
                }
                else
                {
                    CompareNodes(leftArr[i], rightArr[i], childPath, propertyName, changes, cancellationToken);
                }
            }

            return;
        }

        if (left is JsonValue leftPrim && right is JsonValue rightPrim && AreValuesSemanticallyEqual(leftPrim, rightPrim))
        {
            return;
        }

        var leftDisplay = FormatNodeCompact(left);
        var rightDisplay = FormatNodeCompact(right);
        if (string.Equals(leftDisplay, rightDisplay, StringComparison.Ordinal))
        {
            return;
        }

        var delta = TryComputeNumericDelta(left, right);
        changes.Add(new JsonDiffEntry(
            JsonDiffEntryKind.Modified,
            StripRootPrefixOrDollar(path),
            propertyName,
            leftDisplay,
            rightDisplay,
            delta,
            changes.Count));
    }

    static bool AreValuesSemanticallyEqual(JsonValue left, JsonValue right)
    {
        if (TryGetNumericValue(left, out var lNum) && TryGetNumericValue(right, out var rNum))
        {
            return lNum == rNum;
        }

        return JsonNode.DeepEquals(left, right);
    }

    static bool TryGetNumericValue(JsonNode? node, out double value)
    {
        value = 0;
        if (node is not JsonValue jv)
        {
            return false;
        }

        if (jv.TryGetValue<double>(out var d) && !double.IsNaN(d) && !double.IsInfinity(d))
        {
            value = d;
            return true;
        }

        if (jv.TryGetValue<long>(out var l))
        {
            value = l;
            return true;
        }

        if (jv.TryGetValue<decimal>(out var dec))
        {
            value = (double)dec;
            return true;
        }

        return false;
    }

    static string? TryComputeNumericDelta(JsonNode? left, JsonNode? right)
    {
        if (!TryGetNumericValue(left, out var l) || !TryGetNumericValue(right, out var r))
        {
            return null;
        }

        var diff = r - l;
        if (Math.Abs(diff) < 1e-12)
        {
            return null;
        }

        var sign = diff > 0 ? "+" : string.Empty;
        var diffStr = Math.Abs(diff - Math.Round(diff)) < 1e-9
            ? $"{sign}{Math.Round(diff).ToString("0", CultureInfo.InvariantCulture)}"
            : $"{sign}{diff.ToString("0.####", CultureInfo.InvariantCulture)}";

        if (Math.Abs(l) > 1e-12)
        {
            var pct = (diff / Math.Abs(l)) * 100.0;
            if (Math.Abs(pct) <= 9999.9)
            {
                var pctSign = pct > 0 ? "+" : string.Empty;
                return $"{diffStr} ({pctSign}{pct.ToString("0.#", CultureInfo.InvariantCulture)}%)";
            }
        }

        return diffStr;
    }

    static string SerializeIndented(JsonNode? node) =>
        node is null ? "null" : node.ToJsonString(IndentedJsonOptions);

    static string FormatNodeCompact(JsonNode? node)
    {
        if (node is null)
        {
            return "null";
        }

        var compact = node.ToJsonString(CompactJsonOptions);
        const int maxLen = 240;
        return compact.Length <= maxLen ? compact : $"{compact[..maxLen]}…";
    }

    static string AppendPropertyPath(string parentPath, string key) =>
        parentPath == "$" ? $"$.{key}" : $"{parentPath}.{key}";

    static string StripRootPrefix(string path) =>
        path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : path;

    static string StripRootPrefixOrDollar(string path) =>
        path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : path;

    static string NormalizeArrayIndicesToWildcard(string path)
    {
        if (!path.Contains('['))
        {
            return path;
        }

        var sb = new System.Text.StringBuilder(path.Length);
        var inBracket = false;
        foreach (var ch in path)
        {
            if (ch == '[')
            {
                inBracket = true;
                sb.Append("[*]");
            }
            else if (ch == ']')
            {
                inBracket = false;
            }
            else if (!inBracket)
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }
}
