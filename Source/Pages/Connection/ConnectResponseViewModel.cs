using System.Globalization;
using mqttMultimeter.Controls;
using mqttMultimeter.Text;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ConnectResponseViewModel() : MqttResponseViewModelBase("CONNACK")
{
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

    public string SessionBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AssignedClientIdentifier
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AssignedClientIdentifierDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string ResponseInformation
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ResponseInformationDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string ServerReference
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ServerReferenceDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public MqttQualityOfServiceLevel? MaximumQoS
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MaximumQoSBadgeText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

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
    } = EmptyPlaceholder;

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
    } = EmptyPlaceholder;

    public string AuthenticationTabHeader
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Authentication";

    public void ApplyResponse(MqttClientConnectResult response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var code = (int)response.ResultCode;
        var codeText = response.ResultCode.ToString();
        var isSuccess = response.ResultCode == MqttClientConnectResultCode.Success;

        ApplyCommonResponseState(
            isSuccess: isSuccess,
            isWarning: false,
            reasonCode: code,
            reasonCodeText: codeText,
            reasonString: response.ReasonString,
            userProperties: response.UserProperties);

        IsSessionPresent = response.IsSessionPresent;
        IsSessionPresentFlag = response.IsSessionPresent;
        SessionBadgeText = response.IsSessionPresent ? "Session Present" : "New Session";

        AssignedClientIdentifier = response.AssignedClientIdentifier ?? string.Empty;
        AssignedClientIdentifierDisplay = FormatOrPlaceholder(AssignedClientIdentifier);

        ResponseInformation = response.ResponseInformation ?? string.Empty;
        ResponseInformationDisplay = FormatOrPlaceholder(ResponseInformation);

        ServerReference = response.ServerReference ?? string.Empty;
        ServerReferenceDisplay = FormatOrPlaceholder(ServerReference);

        MaximumQoS = response.MaximumQoS;
        MaximumQoSBadgeText = $"Max QoS {(int)response.MaximumQoS}";

        RetainAvailable = response.RetainAvailable;
        WildcardSubscriptionAvailable = response.WildcardSubscriptionAvailable;
        SubscriptionIdentifiersAvailable = response.SubscriptionIdentifiersAvailable;
        SharedSubscriptionAvailable = response.SharedSubscriptionAvailable;

        SessionExpiryInterval = response.SessionExpiryInterval;
        SessionExpiryIntervalDisplay = response.SessionExpiryInterval.HasValue
            ? MetricNumberFormatter.FormatSecondsWithDuration(response.SessionExpiryInterval.Value)
            : "Not specified";

        ServerKeepAlive = response.ServerKeepAlive;
        ServerKeepAliveDisplay = response.ServerKeepAlive > 0
            ? MetricNumberFormatter.FormatSecondsWithDuration(response.ServerKeepAlive)
            : "Not specified (client default)";

        ReceiveMaximum = response.ReceiveMaximum;
        ReceiveMaximumDisplay = response.ReceiveMaximum.HasValue
            ? response.ReceiveMaximum.Value.ToString("N0", CultureInfo.InvariantCulture)
            : "Not specified";

        MaximumPacketSize = response.MaximumPacketSize;
        MaximumPacketSizeDisplay = response.MaximumPacketSize.HasValue
            ? ByteSizeFormatter.FormatExactBytes(response.MaximumPacketSize.Value)
            : "Not specified";

        TopicAliasMaximum = response.TopicAliasMaximum;
        TopicAliasMaximumDisplay = response.TopicAliasMaximum > 0
            ? response.TopicAliasMaximum.ToString("N0", CultureInfo.InvariantCulture)
            : "0 (disabled)";

        AuthenticationMethod = response.AuthenticationMethod ?? string.Empty;
        AuthenticationMethodDisplay = FormatOrPlaceholder(AuthenticationMethod);

        AuthenticationData = response.AuthenticationData ?? [];
        HasAuthenticationData = AuthenticationData.Length > 0;
        HasAuthentication = !string.IsNullOrEmpty(AuthenticationMethod) || HasAuthenticationData;
        AuthenticationDataSizeDisplay = HasAuthenticationData
            ? ByteSizeFormatter.FormatExactBytes(AuthenticationData.Length)
            : EmptyPlaceholder;
        AuthenticationTabHeader = HasAuthentication ? "Authentication •" : "Authentication";
    }
}
