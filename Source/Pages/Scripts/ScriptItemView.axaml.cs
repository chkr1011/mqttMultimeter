using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptItemView : UserControl
{
    ScriptItemViewModel? _boundViewModel;
    GridLength _lastReferenceColumnWidth = new(1.1, GridUnitType.Star);

    public ScriptItemView()
    {
        InitializeComponent();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        DetachViewModel();

        if (DataContext is ScriptItemViewModel vm)
        {
            _boundViewModel = vm;
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
            SyncReferenceColumnVisibility(vm.IsReferenceVisible);
        }
    }

    void DetachViewModel()
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _boundViewModel = null;
        }
    }

    void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundViewModel is not null && e.PropertyName == nameof(ScriptItemViewModel.IsReferenceVisible))
        {
            SyncReferenceColumnVisibility(_boundViewModel.IsReferenceVisible);
        }
    }

    void SyncReferenceColumnVisibility(bool isVisible)
    {
        if (PART_EditorAndReferenceGrid.ColumnDefinitions.Count < 3)
        {
            return;
        }

        var refColumn = PART_EditorAndReferenceGrid.ColumnDefinitions[2];
        if (isVisible)
        {
            if (refColumn.Width.Value <= 0)
            {
                refColumn.Width = _lastReferenceColumnWidth.Value > 0
                    ? _lastReferenceColumnWidth
                    : new GridLength(1.1, GridUnitType.Star);
            }
        }
        else
        {
            if (refColumn.Width.Value > 0)
            {
                _lastReferenceColumnWidth = refColumn.Width;
            }

            refColumn.Width = new GridLength(0);
        }
    }
}
