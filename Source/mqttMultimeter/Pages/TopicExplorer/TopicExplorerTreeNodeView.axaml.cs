using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerTreeNodeView : UserControl
{
    TopicExplorerTreeNodeViewModel? _previousViewModel;
    CancellationTokenSource? _highlightCts;
    Control? _highlightedRow;

    public TopicExplorerTreeNodeView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    async void OnCopyTopicPathClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TopicExplorerTreeNodeViewModel viewModel)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(viewModel.FullPath);
        }
    }

    void OnDataContextChanged(object? sender, EventArgs e)
    {
        ClearActiveHighlight();

        if (_previousViewModel is not null)
        {
            _previousViewModel.MessagesChanged -= OnMessagesChanged;
        }

        if (DataContext is TopicExplorerTreeNodeViewModel viewModel)
        {
            _previousViewModel = viewModel;
            viewModel.MessagesChanged += OnMessagesChanged;
        }
        else
        {
            _previousViewModel = null;
        }
    }

    void OnMessagesChanged(object? sender, EventArgs eventArgs)
    {
        if (DataContext is not TopicExplorerTreeNodeViewModel viewModel || !viewModel.OwnerPage.HighlightChanges)
        {
            return;
        }

        var row = this.FindAncestorOfType<TreeDataGridRow>();
        if (row is null)
        {
            return;
        }

        _highlightCts?.Cancel();
        _highlightCts?.Dispose();
        var cts = new CancellationTokenSource();
        _highlightCts = cts;
        _highlightedRow = row;

        row.Classes.Remove("highlight");
        row.Classes.Add("highlight");

        var token = cts.Token;
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1.5), token);
                row.Classes.Remove("highlight");
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer message flash or virtualization row recycle.
            }
        });
    }

    void ClearActiveHighlight()
    {
        _highlightCts?.Cancel();
        _highlightCts?.Dispose();
        _highlightCts = null;

        if (_highlightedRow is not null)
        {
            _highlightedRow.Classes.Remove("highlight");
            _highlightedRow = null;
        }
    }
}
