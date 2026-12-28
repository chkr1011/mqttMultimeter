using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Scripts.Output;

public sealed partial class ScriptConsoleTabView : UserControl
{
    public ScriptConsoleTabView()
    {
        InitializeComponent();
        CopyConsoleButton.Click += OnCopyConsoleClicked;
    }

    void OnCopyConsoleClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ScriptItemViewModel vm && !string.IsNullOrEmpty(vm.ConsoleOutput))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(vm.ConsoleOutput);
        }
    }
}
