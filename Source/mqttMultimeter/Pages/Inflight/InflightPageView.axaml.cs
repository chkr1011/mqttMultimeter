using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using mqttMultimeter.Pages.Inflight.State;

namespace mqttMultimeter.Pages.Inflight;

public sealed partial class InflightPageView : UserControl
{
    const string ExportDialogTitle = "Export Inflight items";
    const double AutoScrollPauseThreshold = 24.0;
    const double AutoScrollResumeThreshold = 12.0;

    static readonly List<FilePickerFileType> ExportDialogFilter =
    [
        new FilePickerFileType("MQTT Inflight item exports")
        {
            Patterns = ["*.mqtt_inflight"]
        }
    ];

    InflightPageViewModel? _boundViewModel;
    ScrollViewer? _gridScrollViewer;
    int _programmaticScrollDepth;

    public InflightPageView()
    {
        InitializeComponent();

        DataContextChanged += OnViewDataContextChanged;
        Loaded += OnViewLoaded;
        PART_Items.TemplateApplied += OnDataGridTemplateApplied;
        PART_Items.SelectionChanged += OnDataGridSelectionChanged;
        PART_Items.AddHandler(PointerPressedEvent, OnDataGridPointerPressed, RoutingStrategies.Tunnel);
        PART_Items.AddHandler(PointerWheelChangedEvent, OnDataGridPointerWheelChanged, RoutingStrategies.Tunnel);
        PART_Items.ContextMenu?.AddHandler(MenuItem.ClickEvent, OnBroaderPrefixMenuItemClick);
    }

    void OnViewDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.ScrollToItemRequested -= OnScrollToItemRequested;
        }

        _boundViewModel = DataContext as InflightPageViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.ScrollToItemRequested += OnScrollToItemRequested;
        }
    }

    void OnViewLoaded(object? sender, RoutedEventArgs e)
    {
        AttachGridScrollViewer();

        if (_boundViewModel?.SelectedItem is { } selected && !ReferenceEquals(PART_Items.SelectedItem, selected))
        {
            PART_Items.SelectedItem = selected;
        }
    }

    void OnDataGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _boundViewModel is null)
        {
            return;
        }

        var selected = PART_Items.SelectedItem as InflightPageItemViewModel;
        if (!ReferenceEquals(_boundViewModel.SelectedItem, selected))
        {
            _boundViewModel.SelectedItem = selected;
        }
    }

    void OnDataGridTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        Dispatcher.UIThread.Post(AttachGridScrollViewer, DispatcherPriority.Loaded);
    }

    void AttachGridScrollViewer()
    {
        var scrollViewer = PART_Items.FindDescendantOfType<ScrollViewer>();
        if (ReferenceEquals(scrollViewer, _gridScrollViewer))
        {
            return;
        }

        if (_gridScrollViewer is not null)
        {
            _gridScrollViewer.ScrollChanged -= OnGridScrollChanged;
        }

        _gridScrollViewer = scrollViewer;

        if (_gridScrollViewer is not null)
        {
            _gridScrollViewer.ScrollChanged += OnGridScrollChanged;
        }
    }

    void OnGridScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_programmaticScrollDepth > 0 || _boundViewModel is null || _gridScrollViewer is null)
        {
            return;
        }

        var maxOffsetY = Math.Max(0, _gridScrollViewer.Extent.Height - _gridScrollViewer.Viewport.Height);
        if (maxOffsetY <= 0)
        {
            return;
        }

        var distanceFromBottom = maxOffsetY - _gridScrollViewer.Offset.Y;

        if (e.OffsetDelta.Y < -0.5 && distanceFromBottom > AutoScrollPauseThreshold)
        {
            _boundViewModel.PauseAutoScroll();
        }
        else if (e.OffsetDelta.Y > 0.5 && distanceFromBottom <= AutoScrollResumeThreshold && !_boundViewModel.IsAutoScrollEnabled)
        {
            _boundViewModel.ResumeAutoScroll();
        }
    }

    void OnScrollToItemRequested(InflightPageItemViewModel item)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _programmaticScrollDepth++;
            try
            {
                PART_Items.ScrollIntoView(item, null);
            }
            finally
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_programmaticScrollDepth > 0)
                    {
                        _programmaticScrollDepth--;
                    }
                }, DispatcherPriority.Loaded);
            }
        }, DispatcherPriority.Background);
    }

    void OnDataGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        var point = e.GetCurrentPoint(PART_Items);
        if (!point.Properties.IsRightButtonPressed)
        {
            return;
        }

        if (e.Source is Visual visual)
        {
            var row = visual as DataGridRow ?? visual.FindAncestorOfType<DataGridRow>();
            if (row?.DataContext is InflightPageItemViewModel item)
            {
                _boundViewModel.SelectedItem = item;
            }
        }
    }

    void OnDataGridPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (_boundViewModel is null || !_boundViewModel.IsAutoScrollEnabled || _gridScrollViewer is null)
        {
            return;
        }

        // Immediately pause auto-scroll when the user scrolls upward with the mouse wheel,
        // even under high incoming traffic where programmatic ScrollIntoView ticks are active.
        if (e.Delta.Y > 0 && _gridScrollViewer.Extent.Height > _gridScrollViewer.Viewport.Height)
        {
            _boundViewModel.PauseAutoScroll();
        }
    }

    void OnPresetNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is InflightPageViewModel vm && vm.SaveFilterPreset())
        {
            e.Handled = true;
        }
    }

    void OnSavePresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel vm)
        {
            vm.SaveFilterPreset();
        }
    }

    void OnApplyPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: InflightFilterPreset preset } && DataContext is InflightPageViewModel vm)
        {
            vm.ApplyFilterPreset(preset);
            PART_PresetsButton.Flyout?.Hide();
        }
    }

    void OnBroaderPrefixMenuItemClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is MenuItem { Tag: string prefix } && DataContext is InflightPageViewModel vm)
        {
            vm.ExcludeTopic(prefix);
        }
    }

    void OnDeletePresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: InflightFilterPreset preset } && DataContext is InflightPageViewModel vm)
        {
            vm.DeleteFilterPreset(preset);
        }
    }

    void OnContextTogglePinClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.TogglePin(item);
        }
    }

    void OnContextJumpToCorrelatedClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.JumpToCorrelated(item);
        }
    }

    void OnContextCompareWithPreviousSameTopicClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.CompareWithPreviousSameTopic(item);
        }
    }

    void OnContextToggleDiffBaselineClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.ToggleDiffBaseline(item);
        }
    }

    void OnContextCompareWithBaselineClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.CompareWithBaseline(item);
        }
    }

    void OnContextPlotPayloadClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.PlotMessage(item);
        }
    }

    void OnContextExcludeTopicClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.ExcludeTopic(item.Topic);
        }
    }

    void OnContextExcludePrefixClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item } vm)
        {
            vm.ExcludeTopicPrefix(item.Topic);
        }
    }

    void OnContextRepeatMessageClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item })
        {
            item.RepeatMessage();
        }
    }

    void OnContextDeleteRetainedClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InflightPageViewModel { SelectedItem: { } item })
        {
            item.DeleteRetainedMessage();
        }
    }

    void OnExportItems(object? _, RoutedEventArgs __)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var filePickerOptions = new FilePickerSaveOptions
                {
                    Title = ExportDialogTitle,
                    FileTypeChoices = ExportDialogFilter
                };

                var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(filePickerOptions);
                if (file == null)
                {
                    return;
                }

                await ((InflightPageViewModel)DataContext!).ExportItems(file.Path.LocalPath);
            }
            catch (FileNotFoundException)
            {
                // Ignore this case!
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
        });
    }

    // It is safe to use async void here, because this is an event handler and we catch all exceptions.
    async void OnImportItems(object? _, RoutedEventArgs __)
    {
        try
        {
            var filePickerOptions = new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = ExportDialogTitle,
                FileTypeFilter = ExportDialogFilter
            };

            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(filePickerOptions);
            if (files.Count == 0)
            {
                return;
            }

            await ((InflightPageViewModel)DataContext!).ImportItems(files[0].Path.LocalPath);
        }
        catch (FileNotFoundException)
        {
            // Ignore this case!
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }
}
