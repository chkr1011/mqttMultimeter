using System.Globalization;
using mqttMultimeter.Controls;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed class SubscriptionResponseViewModel() : MqttResponseViewModelBase("SUBACK")
{
    public string OperationDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string TopicFilterDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public uint? PacketIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PacketIdentifierDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public void ApplyResponse(MqttClientSubscribeResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var firstItem = response.Items.FirstOrDefault();
        var code = firstItem != null ? (int)firstItem.ResultCode : (int?)null;
        var codeText = firstItem != null ? firstItem.ResultCode.ToString() : "Unknown";

        PacketTypeBadgeText = "SUBACK";
        OperationDisplay = "Subscribe (SUBACK)";
        TopicFilterDisplay = FormatOrPlaceholder(firstItem?.TopicFilter?.Topic);

        var isSuccess = code is >= 0 and < 0x80;
        ApplyCommonResponseState(
            isSuccess: isSuccess,
            isWarning: false,
            reasonCode: code,
            reasonCodeText: codeText,
            reasonString: response.ReasonString,
            userProperties: response.UserProperties);

        ApplyPacketIdentifier(response.PacketIdentifier);
    }

    public void ApplyResponse(MqttClientUnsubscribeResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var firstItem = response.Items.FirstOrDefault();
        var code = firstItem != null ? (int)firstItem.ResultCode : (int?)null;
        var codeText = firstItem != null ? firstItem.ResultCode.ToString() : "Unknown";

        PacketTypeBadgeText = "UNSUBACK";
        OperationDisplay = "Unsubscribe (UNSUBACK)";
        TopicFilterDisplay = FormatOrPlaceholder(firstItem?.TopicFilter);

        var isSuccess = firstItem?.ResultCode == MqttClientUnsubscribeResultCode.Success;
        var isWarning = firstItem?.ResultCode == MqttClientUnsubscribeResultCode.NoSubscriptionExisted;

        ApplyCommonResponseState(
            isSuccess: isSuccess,
            isWarning: isWarning,
            reasonCode: code,
            reasonCodeText: codeText,
            reasonString: response.ReasonString,
            userProperties: response.UserProperties);

        ApplyPacketIdentifier(response.PacketIdentifier);
    }

    void ApplyPacketIdentifier(ushort packetIdentifier)
    {
        PacketIdentifier = packetIdentifier;
        PacketIdentifierDisplay = packetIdentifier.ToString(CultureInfo.InvariantCulture);
    }
}
