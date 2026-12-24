using System;
using System.Threading.Tasks;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Publish;

public sealed class PublishItemViewModel : BaseViewModel
{
    public PublishItemViewModel(PublishPageViewModel ownerPage)
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));

        PayloadFormatIndicator.IsUnspecified = true;
        Response.UserProperties.IsReadOnly = true;
    }

    public string? ContentType
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public uint MessageExpiryInterval
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public PublishPageViewModel OwnerPage { get; }

    public string Payload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public BufferFormat PayloadFormat
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public PayloadFormatIndicatorSelectorViewModel PayloadFormatIndicator { get; } = new();

    public QualityOfServiceLevelSelectorViewModel QualityOfServiceLevel { get; } = new();

    public PublishResponseViewModel Response { get; } = new();

    public string? ResponseTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool Retain
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public uint SubscriptionIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? Topic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ushort TopicAlias
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public UserPropertiesViewModel UserProperties { get; } = new();

    public Task Publish()
    {
        return OwnerPage.PublishItem(this);
    }
}