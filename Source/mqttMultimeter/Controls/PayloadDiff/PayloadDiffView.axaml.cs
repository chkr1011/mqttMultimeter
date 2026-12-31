using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using mqttMultimeter.Services.Diff;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Controls.PayloadDiff;

public sealed partial class PayloadDiffView : UserControl
{
    PayloadDiffViewModel? _boundViewModel;

    public PayloadDiffView()
    {
        InitializeComponent();
        DataContextChanged += OnViewDataContextChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ScriptHookService.Current is not null)
        {
            ScriptHookService.Current.HooksChanged += OnScriptHooksChanged;
        }

        _boundViewModel?.RebuildAvailableFormats();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (ScriptHookService.Current is not null)
        {
            ScriptHookService.Current.HooksChanged -= OnScriptHooksChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    void OnScriptHooksChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() => _boundViewModel?.RebuildAvailableFormats());
    }

    void OnViewDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.ScrollToRowRequested -= OnScrollToRowRequested;
        }

        _boundViewModel = DataContext as PayloadDiffViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.ScrollToRowRequested += OnScrollToRowRequested;
        }
    }

    void OnScrollToRowRequested(PayloadDiffViewMode mode, int rowIndex)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ListBox? target = mode switch
            {
                PayloadDiffViewMode.SemanticJson => PART_JsonChangesList,
                PayloadDiffViewMode.SideBySide => PART_SideBySideList,
                PayloadDiffViewMode.Unified => PART_UnifiedList,
                PayloadDiffViewMode.Hex => PART_HexDiffList,
                _ => null
            };

            if (target is null || rowIndex < 0 || rowIndex >= target.ItemCount)
            {
                return;
            }

            target.ScrollIntoView(rowIndex);
        }, DispatcherPriority.Background);
    }

    void OnCopyDiffClick(object? sender, RoutedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        var text = _boundViewModel.BuildCopyDiffText();
        if (!string.IsNullOrEmpty(text))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(text);
        }
    }

    void OnIgnoredFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _boundViewModel?.AddIgnoredFieldFromInput();
            e.Handled = true;
        }
    }

    void OnRemoveIgnoredFieldClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string fieldName })
        {
            _boundViewModel?.RemoveIgnoredField(fieldName);
        }
    }

    void OnIgnoreJsonRowFieldClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string fieldName })
        {
            _boundViewModel?.IgnoreField(fieldName);
        }
    }

    void OnExpandCollapsedClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int groupId })
        {
            _boundViewModel?.ExpandCollapsedGroup(groupId);
        }
    }
}
