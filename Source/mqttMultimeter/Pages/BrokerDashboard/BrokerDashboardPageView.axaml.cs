using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.BrokerDashboard;

public sealed partial class BrokerDashboardPageView : UserControl
{
    BrokerDashboardPageViewModel? _attachedViewModel;

    public BrokerDashboardPageView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    BrokerDashboardPageViewModel? ViewModel => DataContext as BrokerDashboardPageViewModel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachViewModel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    void OnDataContextChanged(object? sender, EventArgs e)
    {
        DetachViewModel();
        if (VisualRoot is not null)
        {
            AttachViewModel();
        }
    }

    void AttachViewModel()
    {
        if (DataContext is not BrokerDashboardPageViewModel vm || ReferenceEquals(_attachedViewModel, vm))
        {
            return;
        }

        DetachViewModel();
        _attachedViewModel = vm;
        _attachedViewModel.DetachDetailWindowRequested += OnDetachDetailWindowRequested;
    }

    void DetachViewModel()
    {
        if (_attachedViewModel is null)
        {
            return;
        }

        _attachedViewModel.DetachDetailWindowRequested -= OnDetachDetailWindowRequested;
        _attachedViewModel = null;
    }

    void OnDetachDetailWindowRequested(SysMetricDetailViewModel detail)
    {
        var viewModel = _attachedViewModel;
        SysMetricDetailWindow.ShowDetached(this, detail, d => viewModel?.RemoveDetachedDetail(d));
    }

    void OnKpiCardPressed(SysMetricCardViewModel card) => ViewModel?.OpenCardDetail(card);

    void OnKpiCardUnpinRequested(SysMetricCardViewModel card) => ViewModel?.UnpinCard(card);

    void OnPinRawMetricClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.TogglePinTopic(rawMetric);
            e.Handled = true;
        }
    }

    void OnRawSparklinePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.OpenRawMetricDetail(rawMetric);
            e.Handled = true;
        }
    }

    void OnRawMetricDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: SysRawMetricViewModel rawMetric })
        {
            ViewModel?.OpenRawMetricDetail(rawMetric);
        }
    }
}
