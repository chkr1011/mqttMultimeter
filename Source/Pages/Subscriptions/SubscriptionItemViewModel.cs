using System.Threading.Tasks;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed class SubscriptionItemViewModel(SubscriptionsPageViewModel ownerPage) : BaseViewModel
{
    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool NoLocal
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public SubscriptionsPageViewModel OwnerPage { get; } = ownerPage;

    public QualityOfServiceLevelSelectorViewModel QualityOfServiceLevel { get; } = new();

    public SubscriptionResponseViewModel Response { get; } = new();

    public bool RetainAsPublished
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public RetainHandlingSelectorViewModel RetainHandling { get; } = new();

    public string Topic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public UserPropertiesViewModel UserProperties { get; } = new();

    public Task Subscribe()
    {
        return OwnerPage.SubscribeItem(this);
    }

    public Task Unsubscribe()
    {
        return OwnerPage.UnsubscribeItem(this);
    }
}