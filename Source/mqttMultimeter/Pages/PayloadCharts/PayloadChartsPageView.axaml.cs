using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.PayloadCharts.State;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed partial class PayloadChartsPageView : UserControl
{
    static readonly List<FilePickerFileType> CsvFileTypes =
    [
        new("CSV files") { Patterns = ["*.csv"] }
    ];

    static readonly List<FilePickerFileType> PngFileTypes =
    [
        new("PNG image") { Patterns = ["*.png"] }
    ];

    PayloadChartsPageViewModel? _boundViewModel;

    public PayloadChartsPageView()
    {
        InitializeComponent();
        DataContextChanged += OnViewDataContextChanged;
        PART_Chart.PropertyChanged += OnChartPropertyChanged;
    }

    void OnViewDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.ResetZoomRequested -= OnResetZoomRequested;
        }

        _boundViewModel = DataContext as PayloadChartsPageViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.ResetZoomRequested += OnResetZoomRequested;
            _boundViewModel.IsChartZoomed = PART_Chart.IsZoomed;
        }
    }

    void OnChartPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MultiSeriesChartControl.IsZoomedProperty && _boundViewModel is not null)
        {
            _boundViewModel.IsChartZoomed = PART_Chart.IsZoomed;
        }
    }

    void OnResetZoomRequested() => PART_Chart.ResetZoom();

    void OnResetZoomClick(object? sender, RoutedEventArgs e) => PART_Chart.ResetZoom();

    void OnAddSeriesClick(object? sender, RoutedEventArgs e)
    {
        if (_boundViewModel is { CanAddManualSeries: true })
        {
            _boundViewModel.AddManualSeries();
        }
    }

    void OnAddSeriesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _boundViewModel is { CanAddManualSeries: true })
        {
            _boundViewModel.AddManualSeries();
            e.Handled = true;
        }
    }

    void OnRemoveSeriesClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PayloadChartSeriesViewModel series } && _boundViewModel is not null)
        {
            _boundViewModel.RemoveSeries(series);
        }
    }

    void OnPresetNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _boundViewModel is not null && _boundViewModel.SavePreset())
        {
            e.Handled = true;
        }
    }

    void OnSavePresetClick(object? sender, RoutedEventArgs e)
    {
        _boundViewModel?.SavePreset();
    }

    void OnLoadPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PayloadChartPreset preset } && _boundViewModel is not null)
        {
            _boundViewModel.LoadPreset(preset);
            PART_PresetsButton.Flyout?.Hide();
        }
    }

    void OnDeletePresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PayloadChartPreset preset } && _boundViewModel is not null)
        {
            _boundViewModel.DeletePreset(preset);
        }
    }

    void OnExportCsvClick(object? sender, RoutedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is null)
                {
                    return;
                }

                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export chart data to CSV",
                    SuggestedFileName = $"mqtt-chart-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                    FileTypeChoices = CsvFileTypes
                });

                if (file is null)
                {
                    return;
                }

                var csv = _boundViewModel.ExportCsv();
                await using var stream = await file.OpenWriteAsync();
                await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                await writer.WriteAsync(csv);
            }
            catch (Exception ex)
            {
                App.ShowException(ex);
            }
        });
    }

    void OnExportPngClick(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is null)
                {
                    return;
                }

                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export chart image to PNG",
                    SuggestedFileName = $"mqtt-chart-{DateTime.Now:yyyyMMdd-HHmmss}.png",
                    FileTypeChoices = PngFileTypes
                });

                if (file is null)
                {
                    return;
                }

                await using var stream = await file.OpenWriteAsync();
                PART_Chart.RenderToPng(stream);
            }
            catch (Exception ex)
            {
                App.ShowException(ex);
            }
        });
    }
}
