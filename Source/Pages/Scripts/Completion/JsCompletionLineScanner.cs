using System.Text.RegularExpressions;

namespace mqttMultimeter.Pages.Scripts.Completion;

internal static partial class JsCompletionLineScanner
{
    [GeneratedRegex(@"(?:client\.(?<clientCall>connect|publishItem|subscribeItem|unsubscribeItem)|state\.(?<stateCall>get|set|increment|remove|delete|has))\s*\(\s*(?<quote>[""']?)(?<arg>[^""'\r\n)]*)$", RegexOptions.CultureInvariant)]
    public static partial Regex CallStringArgRegex();

    [GeneratedRegex(@"(?<owner>[A-Za-z_$][A-Za-z0-9_$]*)\s*\.\s*(?<prefix>[A-Za-z0-9_$]*)$", RegexOptions.CultureInvariant)]
    public static partial Regex MemberAccessRegex();

    [GeneratedRegex(@"(?:const|let|var)\s+(?<var>[A-Za-z_$][A-Za-z0-9_$]*)\s*=\s*(?:await\s+)?client\.waitForMessage\b", RegexOptions.CultureInvariant)]
    private static partial Regex InferredMessageVarRegex();

    [GeneratedRegex(@"function\s+(?:decode|handle|prePublish|transform|respond|onMessage)\s*\(\s*(?<param>[A-Za-z_$][A-Za-z0-9_$]*)", RegexOptions.CultureInvariant)]
    private static partial Regex HookFunctionParamRegex();

    public static string ResolveOwnerType(string identifier, string fullText)
    {
        if (identifier is "client" or "message" or "state" or "console" or "JSON")
        {
            return identifier;
        }

        foreach (Match match in InferredMessageVarRegex().Matches(fullText))
        {
            if (string.Equals(match.Groups["var"].Value, identifier, StringComparison.Ordinal))
            {
                return "message";
            }
        }

        foreach (Match match in HookFunctionParamRegex().Matches(fullText))
        {
            if (string.Equals(match.Groups["param"].Value, identifier, StringComparison.Ordinal))
            {
                return "message";
            }
        }

        return identifier;
    }

    public static bool MatchesPrefix(string candidate, string prefix)
    {
        return string.IsNullOrEmpty(prefix) ||
               candidate.Contains(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static int FindCurrentLineStart(string text, int offset)
    {
        for (var i = offset - 1; i >= 0; i--)
        {
            if (text[i] is '\n' or '\r')
            {
                return i + 1;
            }
        }

        return 0;
    }

    public static bool IsInsideSingleLineComment(string linePrefix)
    {
        var inSingle = false;
        var inDouble = false;
        var inTemplate = false;

        for (var i = 0; i < linePrefix.Length; i++)
        {
            var ch = linePrefix[i];
            if (ch == '\\')
            {
                i++;
                continue;
            }

            if (!inDouble && !inTemplate && ch == '\'')
            {
                inSingle = !inSingle;
            }
            else if (!inSingle && !inTemplate && ch == '"')
            {
                inDouble = !inDouble;
            }
            else if (!inSingle && !inDouble && ch == '`')
            {
                inTemplate = !inTemplate;
            }
            else if (!inSingle && !inDouble && !inTemplate &&
                     ch == '/' && i + 1 < linePrefix.Length && linePrefix[i + 1] == '/')
            {
                return true;
            }
        }

        return false;
    }

    public static string ExtractTrailingIdentifier(string linePrefix)
    {
        var end = linePrefix.Length;
        var start = end;
        while (start > 0 && IsIdentifierChar(linePrefix[start - 1]))
        {
            start--;
        }

        return linePrefix[start..end];
    }

    public static string StripMarkdownBackticks(string markdown)
    {
        return markdown.Replace("`", string.Empty, StringComparison.Ordinal)
            .Replace("**", string.Empty, StringComparison.Ordinal);
    }

    static bool IsIdentifierChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '$';
}
