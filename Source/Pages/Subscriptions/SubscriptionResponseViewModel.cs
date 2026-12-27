using System.Globalization;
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

    public bool HasResponse
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public DateTime? Timestamp
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSuccess
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsWarning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PacketTypeBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "SUBACK";

    public string OperationDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string TopicFilterDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string StatusBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public uint? PacketIdentifier
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PacketIdentifierDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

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

    public string ReasonCodeDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string ReasonString
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ReasonStringDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public bool HasUserProperties
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string UserPropertiesTabHeader
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "User Properties";

    public UserPropertiesViewModel UserProperties { get; } = new();

    public void ApplyResponse(MqttClientSubscribeResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var firstItem = response.Items.FirstOrDefault();
        var code = firstItem != null ? (int)firstItem.ResultCode : (int?)null;
        var codeText = firstItem != null ? firstItem.ResultCode.ToString() : "Unknown";

        HasResponse = true;
        Timestamp = DateTime.Now;
        PacketTypeBadgeText = "SUBACK";
        OperationDisplay = "Subscribe (SUBACK)";
        TopicFilterDisplay = !string.IsNullOrEmpty(firstItem?.TopicFilter?.Topic)
            ? firstItem.TopicFilter.Topic
            : "—";

        IsWarning = false;
        IsSuccess = code is >= 0 and < 0x80;
        IsError = !IsSuccess;

        ApplyCommonFields(code, codeText, response.ReasonString, response.PacketIdentifier, response.UserProperties);
    }

    public void ApplyResponse(MqttClientUnsubscribeResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var firstItem = response.Items.FirstOrDefault();
        var code = firstItem != null ? (int)firstItem.ResultCode : (int?)null;
        var codeText = firstItem != null ? firstItem.ResultCode.ToString() : "Unknown";

        HasResponse = true;
        Timestamp = DateTime.Now;
        PacketTypeBadgeText = "UNSUBACK";
        OperationDisplay = "Unsubscribe (UNSUBACK)";
        TopicFilterDisplay = !string.IsNullOrEmpty(firstItem?.TopicFilter)
            ? firstItem.TopicFilter
            : "—";

        IsSuccess = firstItem?.ResultCode == MqttClientUnsubscribeResultCode.Success;
        IsWarning = firstItem?.ResultCode == MqttClientUnsubscribeResultCode.NoSubscriptionExisted;
        IsError = !IsSuccess && !IsWarning;

        ApplyCommonFields(code, codeText, response.ReasonString, response.PacketIdentifier, response.UserProperties);
    }

    void ApplyCommonFields(
        int? code,
        string codeText,
        string? reasonString,
        ushort packetIdentifier,
        IReadOnlyCollection<MQTTnet.Packets.MqttUserProperty>? userProperties)
    {
        ReasonCode = code;
        ReasonCodeText = codeText;
        ReasonCodeDisplay = code.HasValue ? $"{code.Value} (0x{code.Value:X2}) — {codeText}" : "—";
        StatusBadgeText = code.HasValue ? $"{codeText} · {code.Value} (0x{code.Value:X2})" : codeText;

        ReasonString = reasonString ?? string.Empty;
        ReasonStringDisplay = string.IsNullOrEmpty(ReasonString) ? "—" : ReasonString;

        PacketIdentifier = packetIdentifier;
        PacketIdentifierDisplay = packetIdentifier.ToString(CultureInfo.InvariantCulture);

        UserProperties.Load(userProperties);
        HasUserProperties = UserProperties.Items.Count > 0;
        UserPropertiesTabHeader = HasUserProperties
            ? $"User Properties ({UserProperties.Items.Count})"
            : "User Properties";
    }
}
