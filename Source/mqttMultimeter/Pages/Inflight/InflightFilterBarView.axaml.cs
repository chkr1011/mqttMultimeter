using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Inflight;

public sealed partial class InflightFilterBarView : UserControl
{
    public InflightFilterBarView()
    {
        InitializeComponent();
    }

    void OnRemoveExcludedTopicClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string topic } && DataContext is InflightPageViewModel vm)
        {
            vm.RemoveExcludedTopic(topic);
        }
    }
}
