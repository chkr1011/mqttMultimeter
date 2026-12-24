using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using mqttMultimeter.Pages.Connection.Export;

namespace mqttMultimeter.Pages.Connection;

public sealed partial class ConnectionItemView : UserControl
{
    public ConnectionItemView()
    {
        InitializeComponent();
    }

    void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // It is safe to use async void here, because this is an event handler and we catch all exceptions.
    async void OnExportItem(object? _, RoutedEventArgs __)
    {
        try
        {
            if (DataContext is not ConnectionItemViewModel viewModel)
            {
                return;
            }

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
            {
                return;
            }

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export connection settings",
                SuggestedFileName = ConnectionExportService.CreateSuggestedFileName(viewModel.Name),
                DefaultExtension = "json",
                FileTypeChoices = ConnectionPageView.JsonFileTypeChoices
            });

            if (file == null)
            {
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            await viewModel.ExportAsync(stream);
        }
        catch (FileNotFoundException)
        {
            // Ignore this case.
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }
}