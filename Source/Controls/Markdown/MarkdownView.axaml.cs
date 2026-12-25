using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace mqttMultimeter.Controls.Markdown;

public sealed class MarkdownView : UserControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

    static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);

    readonly StackPanel _rootPanel = new()
    {
        Spacing = 4
    };

    static MarkdownView()
    {
        MarkdownProperty.Changed.AddClassHandler<MarkdownView>((view, _) => view.Rebuild());
    }

    public MarkdownView()
    {
        Content = _rootPanel;
    }

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    void Rebuild()
    {
        _rootPanel.Children.Clear();

        var blocks = MarkdownParser.Parse(Markdown);
        for (var i = 0; i < blocks.Count; i++)
        {
            var control = BuildBlockControl(blocks[i], isFirst: i == 0);
            _rootPanel.Children.Add(control);
        }
    }

    Control BuildBlockControl(MarkdownBlock block, bool isFirst)
    {
        return block switch
        {
            MarkdownHeadingBlock heading => BuildHeading(heading, isFirst),
            MarkdownListItemBlock listItem => BuildListItem(listItem),
            MarkdownCodeBlock codeBlock => BuildCodeBlock(codeBlock),
            MarkdownDividerBlock => BuildDivider(),
            MarkdownParagraphBlock paragraph => BuildParagraph(paragraph, isFirst),
            _ => new TextBlock()
        };
    }

    Control BuildHeading(MarkdownHeadingBlock heading, bool isFirst)
    {
        var textBlock = CreateRichTextBlock(
            heading.Inlines,
            fontSize: heading.Level switch
            {
                1 => 16,
                2 => 14.5,
                3 => 13.5,
                _ => 13
            },
            fontWeight: FontWeight.SemiBold);

        textBlock.Margin = isFirst ? new Thickness(0, 0, 0, 2) : new Thickness(0, 8, 0, 2);
        return textBlock;
    }

    Control BuildParagraph(MarkdownParagraphBlock paragraph, bool isFirst)
    {
        var textBlock = CreateRichTextBlock(paragraph.Inlines, fontSize: 13);
        textBlock.Margin = isFirst ? new Thickness(0) : new Thickness(0, 4, 0, 0);
        return textBlock;
    }

    Control BuildListItem(MarkdownListItemBlock listItem)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(4, 1, 0, 1)
        };

        var marker = new TextBlock
        {
            Text = listItem.Marker,
            FontSize = 13,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        marker.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppSubtleForegroundBrush"));

        var content = CreateRichTextBlock(listItem.Inlines, fontSize: 13);

        Grid.SetColumn(marker, 0);
        Grid.SetColumn(content, 1);
        grid.Children.Add(marker);
        grid.Children.Add(content);
        return grid;
    }

    Control BuildCodeBlock(MarkdownCodeBlock codeBlock)
    {
        var textBlock = new SelectableTextBlock
        {
            Text = codeBlock.Code,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top,
            Classes = { "code_text" }
        };

        var border = new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 4, 0, 4),
            Child = textBlock
        };
        border.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppHeaderSurfaceBrush"));
        border.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppDividerBrush"));

        return border;
    }

    Control BuildDivider()
    {
        var border = new Border
        {
            Height = 1,
            Margin = new Thickness(0, 6, 0, 6)
        };
        border.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppDividerBrush"));
        return border;
    }

    SelectableTextBlock CreateRichTextBlock(
        IReadOnlyList<MarkdownInline> inlines,
        double fontSize,
        FontWeight? fontWeight = null)
    {
        var textBlock = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = fontSize,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (fontWeight.HasValue)
        {
            textBlock.FontWeight = fontWeight.Value;
        }

        var linkRanges = AppendInlines(textBlock.Inlines!, inlines);
        if (linkRanges.Count > 0)
        {
            AttachLinkInteraction(textBlock, linkRanges);
        }

        return textBlock;
    }

    List<LinkRange> AppendInlines(InlineCollection target, IReadOnlyList<MarkdownInline> inlines)
    {
        var monospaceFont = TryFindMonospaceFont();
        var linkRanges = new List<LinkRange>();
        var currentOffset = 0;

        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case MarkdownTextInline textInline:
                    target.Add(new Run(textInline.Text));
                    currentOffset += textInline.Text.Length;
                    break;

                case MarkdownBoldInline boldInline:
                    target.Add(new Bold
                    {
                        Inlines = { new Run(boldInline.Text) }
                    });
                    currentOffset += boldInline.Text.Length;
                    break;

                case MarkdownItalicInline italicInline:
                    target.Add(new Italic
                    {
                        Inlines = { new Run(italicInline.Text) }
                    });
                    currentOffset += italicInline.Text.Length;
                    break;

                case MarkdownCodeInline codeInline:
                    target.Add(new Run(codeInline.Code)
                    {
                        FontFamily = monospaceFont
                    });
                    currentOffset += codeInline.Code.Length;
                    break;

                case MarkdownLinkInline linkInline:
                    var linkRun = new Run(linkInline.Label)
                    {
                        TextDecorations = TextDecorations.Underline
                    };
                    linkRun.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("AppSidebarSelectedIconBrush"));
                    target.Add(linkRun);

                    linkRanges.Add(new LinkRange(currentOffset, linkInline.Label.Length, linkInline.Url));
                    currentOffset += linkInline.Label.Length;
                    break;
            }
        }

        return linkRanges;
    }

    static void AttachLinkInteraction(SelectableTextBlock textBlock, List<LinkRange> linkRanges)
    {
        Point? pressedPoint = null;
        string? pressedUrl = null;

        textBlock.PointerMoved += (_, e) =>
        {
            var url = HitTestLinkUrl(textBlock, e.GetPosition(textBlock), linkRanges);
            if (url is not null)
            {
                textBlock.Cursor = HandCursor;
                ToolTip.SetTip(textBlock, url);
            }
            else
            {
                textBlock.Cursor = TextCursor;
                ToolTip.SetTip(textBlock, null);
            }
        };

        textBlock.PointerExited += (_, _) =>
        {
            textBlock.Cursor = TextCursor;
            ToolTip.SetTip(textBlock, null);
        };

        textBlock.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(textBlock).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var position = e.GetPosition(textBlock);
            var url = HitTestLinkUrl(textBlock, position, linkRanges);
            if (url is not null)
            {
                pressedPoint = position;
                pressedUrl = url;
            }
            else
            {
                pressedPoint = null;
                pressedUrl = null;
            }
        };

        textBlock.PointerReleased += (_, e) =>
        {
            if (pressedUrl is null || pressedPoint is null)
            {
                return;
            }

            var releasePosition = e.GetPosition(textBlock);
            var dx = releasePosition.X - pressedPoint.Value.X;
            var dy = releasePosition.Y - pressedPoint.Value.Y;
            var isClick = (dx * dx) + (dy * dy) <= 16;

            var urlToOpen = pressedUrl;
            pressedPoint = null;
            pressedUrl = null;

            if (isClick && string.IsNullOrEmpty(textBlock.SelectedText))
            {
                OpenUrl(urlToOpen);
            }
        };
    }

    static string? HitTestLinkUrl(TextBlock textBlock, Point point, List<LinkRange> linkRanges)
    {
        var adjusted = new Point(
            point.X - textBlock.Padding.Left,
            point.Y - textBlock.Padding.Top);

        var hit = textBlock.TextLayout.HitTestPoint(adjusted);
        if (!hit.IsInside)
        {
            return null;
        }

        foreach (var range in linkRanges)
        {
            if (hit.TextPosition >= range.Start && hit.TextPosition < range.Start + range.Length)
            {
                return range.Url;
            }
        }

        return null;
    }

    FontFamily TryFindMonospaceFont()
    {
        if (Application.Current?.TryFindResource("MonospaceFontFamily", ActualThemeVariant, out var resource) == true &&
            resource is FontFamily fontFamily)
        {
            return fontFamily;
        }

        return FontFamily.Default;
    }

    static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore browser launch failures.
        }
    }

    readonly record struct LinkRange(int Start, int Length, string Url);
}
