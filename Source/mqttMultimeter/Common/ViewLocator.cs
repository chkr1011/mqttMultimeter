using Avalonia.Controls;
using Avalonia.Controls.Templates;
using mqttMultimeter.Controls;
using mqttMultimeter.Main;
using mqttMultimeter.Pages.BrokerDashboard;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Info;
using mqttMultimeter.Pages.Log;
using mqttMultimeter.Pages.PacketInspector;
using mqttMultimeter.Pages.PayloadCharts;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Scripts;
using mqttMultimeter.Pages.Settings;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Pages.TrafficProfiler;

namespace mqttMultimeter.Common;

sealed class ViewLocator : IDataTemplate
{
    public Control Build(object? viewModel) => BuildControl(viewModel);

    internal static Control BuildControl(object? viewModel)
    {
        if (viewModel is null)
        {
            return new TextBlock();
        }

        Control? control = viewModel switch
        {
            MainViewModel => new MainView(),
            ConnectionPageViewModel => new ConnectionPageView(),
            ConnectionItemViewModel => new ConnectionItemView(),
            PublishPageViewModel => new PublishPageView(),
            PublishItemViewModel => new PublishItemView(),
            SubscriptionsPageViewModel => new SubscriptionsPageView(),
            SubscriptionItemViewModel => new SubscriptionItemView(),
            ScriptsPageViewModel => new ScriptsPageView(),
            ScriptItemViewModel => new ScriptItemView(),
            InflightPageViewModel => new InflightPageView(),
            InflightPageItemViewModel => new InflightPageItemView(),
            PacketInspectorPageViewModel => new PacketInspectorPageView(),
            TopicExplorerPageViewModel => new TopicExplorerPageView(),
            PayloadChartsPageViewModel => new PayloadChartsPageView(),
            PayloadChartItemViewModel => new PayloadChartItemView(),
            PlotPayloadDialogViewModel => new PlotPayloadDialogView(),
            BrokerDashboardPageViewModel => new BrokerDashboardPageView(),
            TrafficProfilerPageViewModel => new TrafficProfilerPageView(),
            SysMetricDetailViewModel => new SysMetricDetailView(),
            TopicExplorerItemViewModel => new TopicExplorerItemView(),
            TopicExplorerTreeNodeViewModel => new TopicExplorerTreeNodeView(),
            RecursiveDeleteRetainedViewModel => new RecursiveDeleteRetainedView(),
            InfoPageViewModel => new InfoPageView(),
            LogPageViewModel => new LogPageView(),
            SettingsPageViewModel => new SettingsPageView(),
            ProgressIndicatorViewModel => new ProgressIndicatorView(),
            QualityOfServiceLevelSelectorViewModel => new QualityOfServiceLevelSelectorView(),
            RetainHandlingSelectorViewModel => new RetainHandlingSelectorView(),
            UpdateAvailableViewModel => new UpdateAvailableView(),
            UserPropertiesViewModel => new UserPropertiesView(),
            _ => null
        };

        if (control is not null)
        {
            control.DataContext = viewModel;
            return control;
        }

        return new TextBlock
        {
            Text = $"View not found for view model {viewModel.GetType().FullName}."
        };
    }

    public bool Match(object? data)
    {
        return data is BaseViewModel;
    }
}