using System.Globalization;
using mqttMultimeter.Controls;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.Publish;

public sealed class PublishResponseViewModel() : MqttResponseViewModelBase("PUBACK")
{
    public string StatusDescription
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public ushort? PacketIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasPacketIdentifier
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PacketIdentifierDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public void ApplyResponse(MqttClientPublishResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var code = (int)response.ReasonCode;
        var codeText = response.ReasonCode.ToString();
        var isWarning = response.ReasonCode == MqttClientPublishReasonCode.NoMatchingSubscribers;
        var isSuccess = response.IsSuccess && !isWarning;

        ApplyCommonResponseState(
            isSuccess: isSuccess,
            isWarning: isWarning,
            reasonCode: code,
            reasonCodeText: codeText,
            reasonString: response.ReasonString,
            userProperties: response.UserProperties);

        StatusDescription = IsSuccess
            ? "Accepted by broker"
            : IsWarning
                ? "Accepted, but no matching subscribers"
                : "Rejected by broker";

        PacketIdentifier = response.PacketIdentifier;
        HasPacketIdentifier = response.PacketIdentifier.HasValue;
        PacketIdentifierDisplay = response.PacketIdentifier.HasValue
            ? response.PacketIdentifier.Value.ToString(CultureInfo.InvariantCulture)
            : "— (QoS 0)";
        PacketTypeBadgeText = response.PacketIdentifier.HasValue ? "PUBACK / PUBCOMP" : "QoS 0";
    }
}
