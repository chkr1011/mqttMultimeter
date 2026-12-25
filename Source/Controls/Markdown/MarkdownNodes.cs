namespace mqttMultimeter.Controls.Markdown;

public abstract record MarkdownInline;

public sealed record MarkdownTextInline(string Text) : MarkdownInline;

public sealed record MarkdownBoldInline(string Text) : MarkdownInline;

public sealed record MarkdownItalicInline(string Text) : MarkdownInline;

public sealed record MarkdownCodeInline(string Code) : MarkdownInline;

public sealed record MarkdownLinkInline(string Label, string Url) : MarkdownInline;

public abstract record MarkdownBlock;

public sealed record MarkdownHeadingBlock(int Level, IReadOnlyList<MarkdownInline> Inlines) : MarkdownBlock;

public sealed record MarkdownParagraphBlock(IReadOnlyList<MarkdownInline> Inlines) : MarkdownBlock;

public sealed record MarkdownListItemBlock(string Marker, IReadOnlyList<MarkdownInline> Inlines) : MarkdownBlock;

public sealed record MarkdownCodeBlock(string Code) : MarkdownBlock;

public sealed record MarkdownDividerBlock : MarkdownBlock;
