using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.Publish;

public sealed class PublishResponseViewModel : BaseViewModel
{
    public PublishResponseViewModel()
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
    } = "PUBACK";

    public string StatusBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string StatusDescription
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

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
    } = "—";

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

    public string ReasonCodeDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string? ReasonString
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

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

    public void ApplyResponse(MqttClientPublishResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var code = (int)response.ReasonCode;
        var codeText = response.ReasonCode.ToString();

        HasResponse = true;
        Timestamp = DateTime.Now;

        IsWarning = response.ReasonCode == MqttClientPublishReasonCode.NoMatchingSubscribers;
        IsSuccess = response.IsSuccess && !IsWarning;
        IsError = !response.IsSuccess;

        ReasonCode = code;
        ReasonCodeText = codeText;
        ReasonCodeDisplay = $"{code} (0x{code:X2}) — {codeText}";
        StatusBadgeText = $"{codeText} · {code} (0x{code:X2})";
        StatusDescription = IsSuccess
            ? "Accepted by broker"
            : IsWarning
                ? "Accepted, but no matching subscribers"
                : "Rejected by broker";

        ReasonString = response.ReasonString;
        ReasonStringDisplay = string.IsNullOrEmpty(response.ReasonString) ? "—" : response.ReasonString;

        PacketIdentifier = response.PacketIdentifier;
        HasPacketIdentifier = response.PacketIdentifier.HasValue;
        PacketIdentifierDisplay = response.PacketIdentifier.HasValue
            ? response.PacketIdentifier.Value.ToString(CultureInfo.InvariantCulture)
            : "— (QoS 0)";
        PacketTypeBadgeText = response.PacketIdentifier.HasValue ? "PUBACK / PUBCOMP" : "QoS 0";

        UserProperties.Load(response.UserProperties);
        HasUserProperties = UserProperties.Items.Count > 0;
        UserPropertiesTabHeader = HasUserProperties
            ? $"User Properties ({UserProperties.Items.Count})"
            : "User Properties";
    }
}
