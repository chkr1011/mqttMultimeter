using System.Linq;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed class SubscriptionResponseViewModel : BaseViewModel
{
    public SubscriptionResponseViewModel()
    {
        UserProperties.IsReadOnly = true;
    }

    public uint? PacketIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int? ReasonCode
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ReasonCodeText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ReasonString
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public UserPropertiesViewModel UserProperties { get; } = new();

    public void ApplyResponse(MqttClientSubscribeResult response)
    {
        ReasonCodeText = response.Items.First().ResultCode.ToString();
        ReasonCode = (int)response.Items.First().ResultCode;
        ReasonString = response.ReasonString;
        PacketIdentifier = response.PacketIdentifier;
        UserProperties.Load(response.UserProperties);
    }

    public void ApplyResponse(MqttClientUnsubscribeResult response)
    {
        ReasonCodeText = response.Items.First().ResultCode.ToString();
        ReasonCode = (int)response.Items.First().ResultCode;
        ReasonString = response.ReasonString;
        PacketIdentifier = response.PacketIdentifier;
        UserProperties.Load(response.UserProperties);
    }
}