using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace mqttMultimeter.Controls;

public sealed partial class ErrorBox : UserControl
{
    public ErrorBox()
    {
        InitializeComponent();
    }

    public event EventHandler? Closed;

    void OnButtonCloseClicked(object? sender, RoutedEventArgs e)
    {
        Closed?.Invoke(this, EventArgs.Empty);
    }

    async void OnButtonCopyClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not ErrorBoxViewModel viewModel)
            {
                return;
            }

            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                return;
            }

            var text = string.IsNullOrWhiteSpace(viewModel.Exception)
                ? viewModel.Message ?? string.Empty
                : $"{viewModel.Message}\n\n{viewModel.Exception}";

            await clipboard.SetTextAsync(text);
        }
        catch
        {
            // Clipboard failures should not trigger a secondary error box.
        }
    }
}
