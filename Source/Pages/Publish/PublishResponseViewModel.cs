using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.Publish;

public sealed class PublishResponseViewModel : BaseViewModel
{
    public ushort? PacketIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int? ReasonCode
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? ReasonCodeText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? ReasonString
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public UserPropertiesViewModel UserProperties { get; } = new();

    public void ApplyResponse(MqttClientPublishResult response)
    {
        ReasonCode = (int)response.ReasonCode;
        ReasonCodeText = response.ReasonCode.ToString();
        ReasonString = response.ReasonString;
        PacketIdentifier = response.PacketIdentifier;
        UserProperties.Load(response.UserProperties);
    }
}