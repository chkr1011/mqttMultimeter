using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace mqttMultimeter.Controls.Markdown;

public sealed class MarkdownView : UserControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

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
        var textBlock = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold,
            FontSize = heading.Level switch
            {
                1 => 16,
                2 => 14.5,
                3 => 13.5,
                _ => 13
            },
            Margin = isFirst ? new Thickness(0, 0, 0, 2) : new Thickness(0, 8, 0, 2)
        };

        AppendInlines(textBlock.Inlines!, heading.Inlines);
        return textBlock;
    }

    Control BuildParagraph(MarkdownParagraphBlock paragraph, bool isFirst)
    {
        var textBlock = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            LineHeight = 19,
            Margin = isFirst ? new Thickness(0) : new Thickness(0, 4, 0, 0)
        };

        AppendInlines(textBlock.Inlines!, paragraph.Inlines);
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
            FontSize = 12.5,
            LineHeight = 19,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        marker.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppSubtleForegroundBrush"));

        var content = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            LineHeight = 19
        };
        AppendInlines(content.Inlines!, listItem.Inlines);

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

    void AppendInlines(InlineCollection target, IReadOnlyList<MarkdownInline> inlines)
    {
        var monospaceFont = TryFindMonospaceFont();

        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case MarkdownTextInline textInline:
                    target.Add(new Run(textInline.Text));
                    break;

                case MarkdownBoldInline boldInline:
                    target.Add(new Bold
                    {
                        Inlines = { new Run(boldInline.Text) }
                    });
                    break;

                case MarkdownItalicInline italicInline:
                    target.Add(new Italic
                    {
                        Inlines = { new Run(italicInline.Text) }
                    });
                    break;

                case MarkdownCodeInline codeInline:
                    var codeRun = new Run(codeInline.Code)
                    {
                        FontFamily = monospaceFont
                    };
                    target.Add(codeRun);
                    break;

                case MarkdownLinkInline linkInline:
                    target.Add(BuildLinkInline(linkInline));
                    break;
            }
        }
    }

    Inline BuildLinkInline(MarkdownLinkInline link)
    {
        var labelText = new TextBlock
        {
            Text = link.Label,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        };

        var button = new HyperlinkButton
        {
            Content = labelText,
            Padding = new Thickness(0),
            MinHeight = 0,
            MinWidth = 0,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        ToolTip.SetTip(button, link.Url);

        button.Click += (_, e) =>
        {
            OpenUrl(link.Url);
            e.Handled = true;
        };

        return new InlineUIContainer
        {
            BaselineAlignment = BaselineAlignment.Center,
            Child = button
        };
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
}
