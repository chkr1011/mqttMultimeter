using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ConnectResponseViewModel : BaseViewModel
{
    public ConnectResponseViewModel()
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

    public bool IsError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool? IsSessionPresent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSessionPresentFlag
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string StatusBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string SessionBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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

    public string AssignedClientIdentifier
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AssignedClientIdentifierDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string ResponseInformation
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ResponseInformationDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string ServerReference
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ServerReferenceDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public MqttQualityOfServiceLevel? MaximumQoS
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MaximumQoSBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public bool RetainAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool WildcardSubscriptionAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool SubscriptionIdentifiersAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool SharedSubscriptionAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public uint? SessionExpiryInterval
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SessionExpiryIntervalDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Not specified";

    public ushort? ServerKeepAlive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ServerKeepAliveDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Not specified";

    public ushort? ReceiveMaximum
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ReceiveMaximumDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Not specified";

    public uint? MaximumPacketSize
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MaximumPacketSizeDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Not specified";

    public ushort? TopicAliasMaximum
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string TopicAliasMaximumDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "0 (disabled)";

    public string AuthenticationMethod
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AuthenticationMethodDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public byte[] AuthenticationData
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public bool HasAuthenticationData
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasAuthentication
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string AuthenticationDataSizeDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string AuthenticationTabHeader
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Authentication";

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

    public void ApplyResponse(MqttClientConnectResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var code = (int)response.ResultCode;
        var codeText = response.ResultCode.ToString();

        HasResponse = true;
        Timestamp = DateTime.Now;
        IsSuccess = response.ResultCode == MqttClientConnectResultCode.Success;
        IsError = !IsSuccess;

        ReasonCode = code;
        ReasonCodeText = codeText;
        ReasonCodeDisplay = $"{code} (0x{code:X2}) — {codeText}";
        StatusBadgeText = $"{codeText} · {code} (0x{code:X2})";

        ReasonString = response.ReasonString ?? string.Empty;
        ReasonStringDisplay = string.IsNullOrEmpty(ReasonString) ? "—" : ReasonString;

        IsSessionPresent = response.IsSessionPresent;
        IsSessionPresentFlag = response.IsSessionPresent;
        SessionBadgeText = response.IsSessionPresent ? "Session Present" : "New Session";

        AssignedClientIdentifier = response.AssignedClientIdentifier ?? string.Empty;
        AssignedClientIdentifierDisplay = string.IsNullOrEmpty(AssignedClientIdentifier) ? "—" : AssignedClientIdentifier;

        ResponseInformation = response.ResponseInformation ?? string.Empty;
        ResponseInformationDisplay = string.IsNullOrEmpty(ResponseInformation) ? "—" : ResponseInformation;

        ServerReference = response.ServerReference ?? string.Empty;
        ServerReferenceDisplay = string.IsNullOrEmpty(ServerReference) ? "—" : ServerReference;

        MaximumQoS = response.MaximumQoS;
        MaximumQoSBadgeText = $"Max QoS {(int)response.MaximumQoS}";

        RetainAvailable = response.RetainAvailable;
        WildcardSubscriptionAvailable = response.WildcardSubscriptionAvailable;
        SubscriptionIdentifiersAvailable = response.SubscriptionIdentifiersAvailable;
        SharedSubscriptionAvailable = response.SharedSubscriptionAvailable;

        SessionExpiryInterval = response.SessionExpiryInterval;
        SessionExpiryIntervalDisplay = response.SessionExpiryInterval.HasValue
            ? FormatSeconds(response.SessionExpiryInterval.Value)
            : "Not specified";

        ServerKeepAlive = response.ServerKeepAlive;
        ServerKeepAliveDisplay = response.ServerKeepAlive > 0
            ? FormatSeconds(response.ServerKeepAlive)
            : "Not specified (client default)";

        ReceiveMaximum = response.ReceiveMaximum;
        ReceiveMaximumDisplay = response.ReceiveMaximum.HasValue
            ? response.ReceiveMaximum.Value.ToString("N0", CultureInfo.InvariantCulture)
            : "Not specified";

        MaximumPacketSize = response.MaximumPacketSize;
        MaximumPacketSizeDisplay = response.MaximumPacketSize.HasValue
            ? FormatByteSize(response.MaximumPacketSize.Value)
            : "Not specified";

        TopicAliasMaximum = response.TopicAliasMaximum;
        TopicAliasMaximumDisplay = response.TopicAliasMaximum > 0
            ? response.TopicAliasMaximum.ToString("N0", CultureInfo.InvariantCulture)
            : "0 (disabled)";

        AuthenticationMethod = response.AuthenticationMethod ?? string.Empty;
        AuthenticationMethodDisplay = string.IsNullOrEmpty(AuthenticationMethod) ? "—" : AuthenticationMethod;

        AuthenticationData = response.AuthenticationData ?? [];
        HasAuthenticationData = AuthenticationData.Length > 0;
        HasAuthentication = !string.IsNullOrEmpty(AuthenticationMethod) || HasAuthenticationData;
        AuthenticationDataSizeDisplay = HasAuthenticationData
            ? FormatByteSize((uint)AuthenticationData.Length)
            : "—";
        AuthenticationTabHeader = HasAuthentication ? "Authentication •" : "Authentication";

        UserProperties.Load(response.UserProperties);
        HasUserProperties = UserProperties.Items.Count > 0;
        UserPropertiesTabHeader = HasUserProperties
            ? $"User Properties ({UserProperties.Items.Count})"
            : "User Properties";
    }

    static string FormatSeconds(uint seconds)
    {
        if (seconds == 0)
        {
            return "0 s";
        }

        var formatted = seconds.ToString("N0", CultureInfo.InvariantCulture);
        if (seconds < 60)
        {
            return $"{formatted} s";
        }

        var span = TimeSpan.FromSeconds(seconds);
        if (span.TotalDays >= 1)
        {
            return $"{formatted} s ({span.Days}d {span.Hours}h {span.Minutes}m)";
        }

        if (span.TotalHours >= 1)
        {
            return $"{formatted} s ({span.Hours}h {span.Minutes}m {span.Seconds}s)";
        }

        return $"{formatted} s ({span.Minutes}m {span.Seconds}s)";
    }

    static string FormatByteSize(uint bytes)
    {
        var exact = bytes.ToString("N0", CultureInfo.InvariantCulture);
        return bytes switch
        {
            >= 1024 * 1024 => $"{exact} bytes ({bytes / (1024.0 * 1024.0):F2} MiB)",
            >= 1024 => $"{exact} bytes ({bytes / 1024.0:F2} KiB)",
            1 => "1 byte",
            _ => $"{exact} bytes"
        };
    }
}
