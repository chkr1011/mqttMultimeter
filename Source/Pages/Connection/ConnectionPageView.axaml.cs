using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace mqttMultimeter.Pages.Connection;

public sealed partial class ConnectionPageView : UserControl
{
    internal static readonly List<FilePickerFileType> JsonFileTypeChoices =
    [
        new FilePickerFileType("JSON files")
        {
            Patterns = ["*.json"]
        }
    ];

    public ConnectionPageView()
    {
        InitializeComponent();
    }

    void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // It is safe to use async void here, because this is an event handler and we catch all exceptions.
    async void OnExportAllItems(object? _, RoutedEventArgs __)
    {
        try
        {
            if (DataContext is not ConnectionPageViewModel viewModel)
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
                SuggestedFileName = "connections.json",
                DefaultExtension = "json",
                FileTypeChoices = JsonFileTypeChoices
            });

            if (file == null)
            {
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            await viewModel.ExportAllAsync(stream);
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

    // It is safe to use async void here, because this is an event handler and we catch all exceptions.
    async void OnImportItems(object? _, RoutedEventArgs __)
    {
        try
        {
            if (DataContext is not ConnectionPageViewModel viewModel)
            {
                return;
            }

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
            {
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = "Import connection settings",
                FileTypeFilter = JsonFileTypeChoices
            });

            if (files.Count == 0)
            {
                return;
            }

            await using var stream = await files[0].OpenReadAsync();
            await viewModel.ImportAsync(stream);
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