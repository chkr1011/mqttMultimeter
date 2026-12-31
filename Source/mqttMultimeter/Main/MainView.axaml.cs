using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using ViewLocator = mqttMultimeter.Common.ViewLocator;

namespace mqttMultimeter.Main;

public sealed partial class MainView : UserControl
{
    readonly Dictionary<BasePageViewModel, Control> _pageViews = [];
    MainViewModel? _boundViewModel;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += OnViewDataContextChanged;
    }

    void OnViewDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _pageViews.Clear();
        PART_PageHost.Children.Clear();

        _boundViewModel = DataContext as MainViewModel;

        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ShowPage(_boundViewModel.SelectedPage);
        }
    }

    void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundViewModel is not null && (e.PropertyName is nameof(MainViewModel.SelectedPage) or null))
        {
            ShowPage(_boundViewModel.SelectedPage);
        }
    }

    void ShowPage(BasePageViewModel? selectedPage)
    {
        if (selectedPage is not null && !_pageViews.ContainsKey(selectedPage))
        {
            var view = ViewLocator.BuildControl(selectedPage);
            _pageViews[selectedPage] = view;
            PART_PageHost.Children.Add(view);
        }

        foreach (var (page, view) in _pageViews)
        {
            var isActive = ReferenceEquals(page, selectedPage);
            view.IsVisible = isActive;
            view.IsEnabled = isActive;
        }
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
