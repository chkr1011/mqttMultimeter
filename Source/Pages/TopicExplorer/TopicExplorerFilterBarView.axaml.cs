using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed partial class TopicExplorerFilterBarView : UserControl
{
    public TopicExplorerFilterBarView()
    {
        InitializeComponent();
    }

    void OnUnmutePrefixClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prefix } && DataContext is TopicExplorerPageViewModel viewModel)
        {
            viewModel.UnmuteSubtree(prefix);
        }
    }
}
