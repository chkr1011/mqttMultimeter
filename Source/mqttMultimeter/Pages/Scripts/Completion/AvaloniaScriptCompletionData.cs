using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace mqttMultimeter.Pages.Scripts.Completion;

public sealed class AvaloniaScriptCompletionData(ScriptCompletionItem item) : ICompletionData
{
    public IImage? Image => null;

    public string Text => item.Label;

    public double Priority => item.Priority;

    public object Content => BuildItemView();

    public object Description => BuildDescriptionView();

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        textArea.Document.Replace(completionSegment, item.InsertText);
        if (item.CursorOffsetFromEnd > 0)
        {
            var targetOffset = completionSegment.Offset + item.InsertText.Length - item.CursorOffsetFromEnd;
            textArea.Caret.Offset = Math.Clamp(targetOffset, 0, textArea.Document.TextLength);
        }
    }

    Control BuildItemView()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("48,*"),
            Margin = new Thickness(2, 1)
        };

        var badgeBorder = new Border
        {
            Classes = { "badge" },
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            Padding = new Thickness(5, 1),
            Child = new TextBlock
            {
                Text = item.Badge,
                FontSize = 10
            }
        };

        var labelText = new TextBlock
        {
            Text = item.Label,
            Classes = { "code_text" },
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid.SetColumn(badgeBorder, 0);
        Grid.SetColumn(labelText, 1);
        grid.Children.Add(badgeBorder);
        grid.Children.Add(labelText);
        return grid;
    }

    Control BuildDescriptionView()
    {
        var panel = new StackPanel
        {
            Spacing = 4,
            MaxWidth = 420,
            Margin = new Thickness(4, 2)
        };

        panel.Children.Add(new TextBlock
        {
            Text = item.Signature,
            Classes = { "code_text" },
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });

        panel.Children.Add(new TextBlock
        {
            Text = item.Description,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });

        return panel;
    }
}
