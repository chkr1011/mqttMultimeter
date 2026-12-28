using Avalonia.Controls;

namespace mqttMultimeter.Main;

public sealed partial class MainView : UserControl
{
    MainViewModel? _subscribedViewModel;

    public MainView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
    }

    void OnActivatePageRequested(object? sender, EventArgs e)
    {
        var sidebar = this.FindControl<TabControl>("Sidebar");
        if (sidebar is null)
        {
            return;
        }

        foreach (TabItem? tabItem in sidebar.Items)
        {
            if (tabItem is not null && ReferenceEquals(sender, tabItem.Content))
            {
                sidebar.SelectedItem = tabItem;
                break;
            }
        }
    }

    void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.ActivatePageRequested -= OnActivatePageRequested;
        }

        _subscribedViewModel = DataContext as MainViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.ActivatePageRequested += OnActivatePageRequested;
        }
    }
}
