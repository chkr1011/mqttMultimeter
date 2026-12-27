using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using mqttMultimeter.Common;

namespace mqttMultimeter.Controls.Markdown;

internal readonly record struct MarkdownLinkRange(int Start, int Length, string Url);

internal static class MarkdownLinkInteraction
{
    static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);

    public static void Attach(SelectableTextBlock textBlock, IReadOnlyList<MarkdownLinkRange> linkRanges)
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
                BrowserLauncher.TryOpenUrl(urlToOpen);
            }
        };
    }

    static string? HitTestLinkUrl(TextBlock textBlock, Point point, IReadOnlyList<MarkdownLinkRange> linkRanges)
    {
        var adjusted = new Point(
            point.X - textBlock.Padding.Left,
            point.Y - textBlock.Padding.Top);

        var hit = textBlock.TextLayout.HitTestPoint(adjusted);
        if (!hit.IsInside)
        {
            return null;
        }

        for (var i = 0; i < linkRanges.Count; i++)
        {
            var range = linkRanges[i];
            if (hit.TextPosition >= range.Start && hit.TextPosition < range.Start + range.Length)
            {
                return range.Url;
            }
        }

        return null;
    }
}
