using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class RecursiveDeleteRetainedView : UserControl
{
    static readonly IReadOnlyList<FilePickerFileType> BackupFileTypes =
    [
        new FilePickerFileType("MQTT Inflight / Retained Backup")
        {
            Patterns = ["*.mqtt_inflight", "*.json"]
        }
    ];

    public RecursiveDeleteRetainedView()
    {
        InitializeComponent();
    }

    async void OnExportBackupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not RecursiveDeleteRetainedViewModel viewModel)
        {
            return;
        }

        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null)
            {
                return;
            }

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Retained Messages Backup",
                SuggestedFileName = RetainedBackupExportService.CreateSuggestedFileName(viewModel.BranchDisplay),
                DefaultExtension = "mqtt_inflight",
                FileTypeChoices = BackupFileTypes
            });

            if (file is null)
            {
                return;
            }

            await viewModel.ExportBackupAsync(file.Path.LocalPath);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }

    async void OnConfirmDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not RecursiveDeleteRetainedViewModel viewModel)
        {
            return;
        }

        try
        {
            await viewModel.ExecuteDeleteAsync();
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }
}
