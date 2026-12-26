using mqttMultimeter.Common;
using MQTTnet.Packets;
using ReactiveUI;

namespace mqttMultimeter.Controls;

public abstract class MqttResponseViewModelBase : BaseViewModel
{
    protected const string EmptyPlaceholder = "—";

    protected MqttResponseViewModelBase(string defaultPacketTypeBadge = "")
    {
        PacketTypeBadgeText = defaultPacketTypeBadge;
        UserProperties.IsReadOnly = true;
    }

    public bool HasResponse
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public DateTime? Timestamp
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSuccess
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsWarning
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsError
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PacketTypeBadgeText
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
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

    public string ReasonCodeDisplay
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string StatusBadgeText
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ReasonString
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ReasonStringDisplay
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public bool HasUserProperties
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string UserPropertiesTabHeader
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = "User Properties";

    public UserPropertiesViewModel UserProperties { get; } = new();

    protected void ApplyCommonResponseState(
        bool isSuccess,
        bool isWarning,
        int? reasonCode,
        string reasonCodeText,
        string? reasonString,
        IReadOnlyCollection<MqttUserProperty>? userProperties)
    {
        HasResponse = true;
        Timestamp = DateTime.Now;

        IsSuccess = isSuccess;
        IsWarning = isWarning;
        IsError = !isSuccess && !isWarning;

        ReasonCode = reasonCode;
        ReasonCodeText = reasonCodeText;
        ReasonCodeDisplay = reasonCode.HasValue
            ? $"{reasonCode.Value} (0x{reasonCode.Value:X2}) — {reasonCodeText}"
            : EmptyPlaceholder;
        StatusBadgeText = reasonCode.HasValue
            ? $"{reasonCodeText} · {reasonCode.Value} (0x{reasonCode.Value:X2})"
            : reasonCodeText;

        ReasonString = reasonString ?? string.Empty;
        ReasonStringDisplay = FormatOrPlaceholder(reasonString);

        UserProperties.Load(userProperties);
        HasUserProperties = UserProperties.Items.Count > 0;
        UserPropertiesTabHeader = HasUserProperties
            ? $"User Properties ({UserProperties.Items.Count})"
            : "User Properties";
    }

    protected static string FormatOrPlaceholder(string? value)
    {
        return string.IsNullOrEmpty(value) ? EmptyPlaceholder : value;
    }
}
