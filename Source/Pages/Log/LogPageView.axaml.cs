using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace mqttMultimeter.Pages.Log;

public sealed partial class LogPageView : UserControl
{
    public LogPageView()
    {
        InitializeComponent();
    }

    void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // It is safe to use async void here, because this is an event handler and we catch all exceptions.
    async void OnExport(object? _, RoutedEventArgs __)
    {
        try
        {
            var filePickerOptions = new FilePickerSaveOptions
            {
                Title = "Export the log",
                SuggestedFileName = "mqttMultimeter-log",
                DefaultExtension = "txt",
                FileTypeChoices = [FilePickerFileTypes.TextPlain]
            };

            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(filePickerOptions);
            if (file == null)
            {
                return;
            }

            await ((LogPageViewModel)DataContext!).Export(file.Path.LocalPath);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }
}