using System.Text;
using System.Text.RegularExpressions;

namespace mqttMultimeter.Controls.Markdown;

public static partial class MarkdownParser
{
    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^[-*+]\s+(.+)$")]
    private static partial Regex UnorderedListRegex();

    [GeneratedRegex(@"^(\d+\.)\s+(.+)$")]
    private static partial Regex OrderedListRegex();

    [GeneratedRegex(@"^(?:[-*_]\s*){3,}$")]
    private static partial Regex DividerRegex();

    [GeneratedRegex(@"^https?://[^\s<>()]+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrlRegex();

    [GeneratedRegex(@"^https?://github\.com/[^/]+/[^/]+/(?:pull|issues)/(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubPullOrIssueRegex();

    [GeneratedRegex(@"^https?://github\.com/[^/]+/[^/]+/compare/([^\s]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubCompareRegex();

    public static IReadOnlyList<MarkdownBlock> Parse(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return [];
        }

        var normalized = markdown.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var blocks = new List<MarkdownBlock>();
        var paragraphLines = new List<string>();

        var i = 0;
        while (i < lines.Length)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                FlushParagraph(paragraphLines, blocks);
                i++;
                continue;
            }

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph(paragraphLines, blocks);
                var codeBuilder = new StringBuilder();
                i++;

                while (i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                {
                    if (codeBuilder.Length > 0)
                    {
                        codeBuilder.Append('\n');
                    }

                    codeBuilder.Append(lines[i]);
                    i++;
                }

                if (i < lines.Length)
                {
                    i++;
                }

                blocks.Add(new MarkdownCodeBlock(codeBuilder.ToString()));
                continue;
            }

            var headingMatch = HeadingRegex().Match(trimmed);
            if (headingMatch.Success)
            {
                FlushParagraph(paragraphLines, blocks);
                var level = Math.Clamp(headingMatch.Groups[1].Value.Length, 1, 4);
                var text = headingMatch.Groups[2].Value.Trim();
                blocks.Add(new MarkdownHeadingBlock(level, ParseInlines(text)));
                i++;
                continue;
            }

            if (DividerRegex().IsMatch(trimmed))
            {
                FlushParagraph(paragraphLines, blocks);
                blocks.Add(new MarkdownDividerBlock());
                i++;
                continue;
            }

            var unorderedMatch = UnorderedListRegex().Match(trimmed);
            if (unorderedMatch.Success)
            {
                FlushParagraph(paragraphLines, blocks);
                blocks.Add(new MarkdownListItemBlock("•", ParseInlines(unorderedMatch.Groups[1].Value.Trim())));
                i++;
                continue;
            }

            var orderedMatch = OrderedListRegex().Match(trimmed);
            if (orderedMatch.Success)
            {
                FlushParagraph(paragraphLines, blocks);
                blocks.Add(new MarkdownListItemBlock(orderedMatch.Groups[1].Value, ParseInlines(orderedMatch.Groups[2].Value.Trim())));
                i++;
                continue;
            }

            paragraphLines.Add(trimmed);
            i++;
        }

        FlushParagraph(paragraphLines, blocks);
        return blocks;
    }

    public static IReadOnlyList<MarkdownInline> ParseInlines(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var result = new List<MarkdownInline>();
        var buffer = new StringBuilder();
        var index = 0;

        while (index < text.Length)
        {
            if (text[index] == '`')
            {
                var closing = text.IndexOf('`', index + 1);
                if (closing > index + 1)
                {
                    FlushText(buffer, result);
                    result.Add(new MarkdownCodeInline(text[(index + 1)..closing]));
                    index = closing + 1;
                    continue;
                }
            }

            if (text[index] == '[')
            {
                if (TryParseMarkdownLink(text, index, out var label, out var url, out var nextIndex))
                {
                    FlushText(buffer, result);
                    if (IsAllowedLinkUrl(url))
                    {
                        result.Add(new MarkdownLinkInline(label, url));
                    }
                    else
                    {
                        result.Add(new MarkdownTextInline(label));
                    }

                    index = nextIndex;
                    continue;
                }
            }

            if (index + 1 < text.Length &&
                ((text[index] == '*' && text[index + 1] == '*') || (text[index] == '_' && text[index + 1] == '_')))
            {
                var delimiter = text.Substring(index, 2);
                var closing = text.IndexOf(delimiter, index + 2, StringComparison.Ordinal);
                if (closing > index + 2)
                {
                    FlushText(buffer, result);
                    result.Add(new MarkdownBoldInline(text[(index + 2)..closing]));
                    index = closing + 2;
                    continue;
                }
            }

            if (text[index] == '*' && (index + 1 >= text.Length || text[index + 1] != '*'))
            {
                var closing = text.IndexOf('*', index + 1);
                if (closing > index + 1 && !char.IsWhiteSpace(text[index + 1]) && !char.IsWhiteSpace(text[closing - 1]))
                {
                    FlushText(buffer, result);
                    result.Add(new MarkdownItalicInline(text[(index + 1)..closing]));
                    index = closing + 1;
                    continue;
                }
            }

            if ((text[index] == 'h' || text[index] == 'H') &&
                (index == 0 || char.IsWhiteSpace(text[index - 1]) || text[index - 1] == '('))
            {
                var urlMatch = BareUrlRegex().Match(text[index..]);
                if (urlMatch.Success)
                {
                    var rawUrl = TrimTrailingPunctuation(urlMatch.Value);
                    if (IsAllowedLinkUrl(rawUrl))
                    {
                        FlushText(buffer, result);
                        result.Add(new MarkdownLinkInline(FormatBareUrlLabel(rawUrl), rawUrl));
                        index += rawUrl.Length;
                        continue;
                    }
                }
            }

            buffer.Append(text[index]);
            index++;
        }

        FlushText(buffer, result);
        return result;
    }

    static void FlushParagraph(List<string> paragraphLines, List<MarkdownBlock> blocks)
    {
        if (paragraphLines.Count == 0)
        {
            return;
        }

        var joined = string.Join(" ", paragraphLines);
        blocks.Add(new MarkdownParagraphBlock(ParseInlines(joined)));
        paragraphLines.Clear();
    }

    static void FlushText(StringBuilder buffer, List<MarkdownInline> result)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        result.Add(new MarkdownTextInline(buffer.ToString()));
        buffer.Clear();
    }

    static bool TryParseMarkdownLink(string text, int startIndex, out string label, out string url, out int nextIndex)
    {
        label = string.Empty;
        url = string.Empty;
        nextIndex = startIndex;

        var labelEnd = text.IndexOf(']', startIndex + 1);
        if (labelEnd <= startIndex + 1 || labelEnd + 1 >= text.Length || text[labelEnd + 1] != '(')
        {
            return false;
        }

        var urlEnd = text.IndexOf(')', labelEnd + 2);
        if (urlEnd <= labelEnd + 2)
        {
            return false;
        }

        label = text[(startIndex + 1)..labelEnd].Trim();
        url = text[(labelEnd + 2)..urlEnd].Trim();
        nextIndex = urlEnd + 1;
        return !string.IsNullOrEmpty(label) && !string.IsNullOrEmpty(url);
    }

    static string TrimTrailingPunctuation(string url)
    {
        return url.TrimEnd('.', ',', ';', ':', '!', '?', ')');
    }

    static string FormatBareUrlLabel(string url)
    {
        var prOrIssueMatch = GitHubPullOrIssueRegex().Match(url);
        if (prOrIssueMatch.Success)
        {
            return $"#{prOrIssueMatch.Groups[1].Value}";
        }

        var compareMatch = GitHubCompareRegex().Match(url);
        if (compareMatch.Success)
        {
            return compareMatch.Groups[1].Value;
        }

        return url;
    }

    static bool IsAllowedLinkUrl(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }
}
