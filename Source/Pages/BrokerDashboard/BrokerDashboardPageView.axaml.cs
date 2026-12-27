using Avalonia;
using Avalonia.Controls;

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
        var window = new SysMetricDetailWindow
        {
            DataContext = detail
        };

        window.Closed += (_, _) => _attachedViewModel?.RemoveDetachedDetail(detail);
        window.Show();
    }

    void OnTrafficCardDetailRequested(SysMetricCardViewModel card) => ViewModel?.OpenCardDetail(card);

    void OnTrafficTopicDetailRequested(TrafficProfilerTopicViewModel topic) => ViewModel?.OpenTrafficTopicDetail(topic);
}
