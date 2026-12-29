using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using mqttMultimeter.Controls.Charts;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed partial class PayloadChartItemView : UserControl
{
    static readonly List<FilePickerFileType> CsvFileTypes =
    [
        new("CSV files") { Patterns = ["*.csv"] }
    ];

    static readonly List<FilePickerFileType> PngFileTypes =
    [
        new("PNG image") { Patterns = ["*.png"] }
    ];

    PayloadChartItemViewModel? _boundViewModel;

    public PayloadChartItemView()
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

        _boundViewModel = DataContext as PayloadChartItemViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.ResetZoomRequested += OnResetZoomRequested;
            PART_Chart.ResetZoom();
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

    void OnExportCsvClick(object? sender, RoutedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        var chartVm = _boundViewModel;
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is null)
                {
                    return;
                }

                var safeName = SanitizeFileName(chartVm.Name);
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export chart data to CSV",
                    SuggestedFileName = $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                    FileTypeChoices = CsvFileTypes
                });

                if (file is null)
                {
                    return;
                }

                var csv = chartVm.ExportCsv();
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
        var chartName = _boundViewModel?.Name ?? "mqtt-chart";
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is null)
                {
                    return;
                }

                var safeName = SanitizeFileName(chartName);
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export chart image to PNG",
                    SuggestedFileName = $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.png",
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

    static string SanitizeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "mqtt-chart";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray();
        return new string(chars).Trim('-');
    }
}
