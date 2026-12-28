using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using mqttMultimeter.Controls;

namespace mqttMultimeter.Main;

public sealed partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    void OnSidebarDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source
            && (source.FindAncestorOfType<SidebarNavButton>(includeSelf: true) is not null
                || source.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null))
        {
            return;
        }

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.IsSidebarExpanded = !viewModel.IsSidebarExpanded;
            e.Handled = true;
        }
    }
}
