using System.Collections.ObjectModel;
using System.Globalization;
using mqttMultimeter.Controls;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Text;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ConnectResponseViewModel() : MqttResponseViewModelBase("CONNACK")
{
    JwtInspectionResult? _jwtInspection;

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

    // Read-only JWT Claims Inspector state (never stores raw signature or secret).
    public bool HasJwtInspection
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string JwtAlgorithmDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtIssuerDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtSubjectDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtAudiencesDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtScopesDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtRolesDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtExpiryDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = EmptyPlaceholder;

    public string JwtCountdownText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsJwtValid
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsJwtWarning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsJwtError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string JwtHeaderJson
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string JwtPayloadJson
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<JwtClaimEntry> JwtClaims { get; } = [];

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
        UpdateAuthenticationTabHeader();
    }

    public void ApplyJwtInspection(JwtInspectionResult? inspection)
    {
        _jwtInspection = inspection;
        JwtClaims.Clear();

        if (inspection is null)
        {
            HasJwtInspection = false;
            JwtAlgorithmDisplay = EmptyPlaceholder;
            JwtIssuerDisplay = EmptyPlaceholder;
            JwtSubjectDisplay = EmptyPlaceholder;
            JwtAudiencesDisplay = EmptyPlaceholder;
            JwtScopesDisplay = EmptyPlaceholder;
            JwtRolesDisplay = EmptyPlaceholder;
            JwtExpiryDisplay = EmptyPlaceholder;
            JwtCountdownText = string.Empty;
            IsJwtValid = false;
            IsJwtWarning = false;
            IsJwtError = false;
            JwtHeaderJson = string.Empty;
            JwtPayloadJson = string.Empty;
            UpdateAuthenticationTabHeader();
            return;
        }

        HasJwtInspection = true;
        JwtAlgorithmDisplay = inspection.KeyId != "—"
            ? $"{inspection.Algorithm} ({inspection.TokenType}, kid={inspection.KeyId})"
            : $"{inspection.Algorithm} ({inspection.TokenType})";
        JwtIssuerDisplay = inspection.Issuer;
        JwtSubjectDisplay = inspection.Subject;
        JwtAudiencesDisplay = inspection.AudiencesDisplay;
        JwtScopesDisplay = inspection.ScopesDisplay;
        JwtRolesDisplay = inspection.RolesDisplay;
        JwtExpiryDisplay = inspection.ExpiresAtUtc.HasValue
            ? $"{inspection.ExpiresAtUtc.Value:yyyy-MM-dd HH:mm:ss 'UTC'}"
            : "No expiry (exp)";
        JwtHeaderJson = inspection.FormattedHeaderJson;
        JwtPayloadJson = inspection.FormattedPayloadJson;

        foreach (var claim in inspection.HeaderClaims)
        {
            JwtClaims.Add(claim);
        }

        foreach (var claim in inspection.PayloadClaims)
        {
            JwtClaims.Add(claim);
        }

        RefreshJwtCountdown();
        UpdateAuthenticationTabHeader();
    }

    public void RefreshJwtCountdown(DateTimeOffset? nowUtc = null)
    {
        if (_jwtInspection is null)
        {
            return;
        }

        var now = nowUtc ?? DateTimeOffset.UtcNow;
        var status = _jwtInspection.GetValidityStatus(now);
        JwtCountdownText = _jwtInspection.FormatExpiryCountdown(now);
        IsJwtValid = status is JwtValidityStatus.Valid or JwtValidityStatus.NoExpiry;
        IsJwtWarning = status is JwtValidityStatus.ExpiringSoon or JwtValidityStatus.NotYetValid;
        IsJwtError = status == JwtValidityStatus.Expired;
    }

    void UpdateAuthenticationTabHeader()
    {
        HasAuthentication = !string.IsNullOrEmpty(AuthenticationMethod) || HasAuthenticationData || HasJwtInspection;
        AuthenticationDataSizeDisplay = HasAuthenticationData
            ? ByteSizeFormatter.FormatExactBytes(AuthenticationData.Length)
            : EmptyPlaceholder;
        AuthenticationTabHeader = HasAuthentication ? "Authentication •" : "Authentication";
    }
}
