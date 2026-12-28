using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed partial class SubscriptionOptionsTabView : UserControl
{
    public SubscriptionOptionsTabView()
    {
        InitializeComponent();
    }

    void OnPresetColorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex } && DataContext is SubscriptionItemViewModel item)
        {
            item.SelectColorTag(hex);
        }
    }
}
