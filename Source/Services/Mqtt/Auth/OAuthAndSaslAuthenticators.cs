using System.Security.Authentication;
using System.Text;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt.Auth;

/// <summary>
/// Implements RFC 7628 OAUTHBEARER Enhanced Authentication for MQTT 5.0.
/// </summary>
public sealed class OAuthBearerAuthenticator : IEnhancedAuthSession
{
    readonly string _accessToken;
    readonly string? _authorizationId;
    readonly string? _host;
    readonly int? _port;
    string? _serverErrorPayload;

    public OAuthBearerAuthenticator(
        string accessToken,
        string? authorizationId = null,
        string? host = null,
        int? port = null,
        string? methodNameOverride = null)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("OAUTHBEARER authentication requires a non-empty access token.", nameof(accessToken));
        }

        _accessToken = accessToken.Trim();
        _authorizationId = authorizationId;
        _host = host;
        _port = port;
        MethodName = string.IsNullOrWhiteSpace(methodNameOverride) ? "OAUTHBEARER" : methodNameOverride.Trim();
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => true;

    public string? ServerErrorPayload => _serverErrorPayload;

    public byte[] CreateInitialData() =>
        BuildClientInitialResponse(_accessToken, _authorizationId, _host, _port);

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (reasonCode == MqttAuthenticateReasonCode.Success)
        {
            return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true, "OAUTHBEARER authentication succeeded");
        }

        // Per RFC 7628 Section 3.2.2, on error the server sends a JSON error payload and expects
        // a single 0x01 byte dummy client response before sending the final failure status.
        if (!serverData.IsEmpty)
        {
            _serverErrorPayload = Encoding.UTF8.GetString(serverData);
        }

        return new EnhancedAuthStepResult(
            [0x01],
            ShouldSendResponse: true,
            IsComplete: false,
            _serverErrorPayload is not null
                ? $"Broker rejected OAUTHBEARER token: {_serverErrorPayload}"
                : "Sent RFC 7628 error acknowledgement");
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
        ArgumentNullException.ThrowIfNull(connectResult);

        if (connectResult.ResultCode != MqttClientConnectResultCode.Success && !string.IsNullOrEmpty(_serverErrorPayload))
        {
            throw new AuthenticationException($"OAUTHBEARER authentication failed ({connectResult.ResultCode}): {_serverErrorPayload}");
        }
    }

    public static byte[] BuildClientInitialResponse(
        string accessToken,
        string? authorizationId = null,
        string? host = null,
        int? port = null)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("Access token must be non-empty.", nameof(accessToken));
        }

        var gs2Header = ScramAuthenticator.BuildGs2Header(authorizationId);
        var builder = new StringBuilder();
        builder.Append(gs2Header);
        builder.Append('\x01');

        if (!string.IsNullOrWhiteSpace(host))
        {
            builder.Append("host=");
            builder.Append(host.Trim());
            builder.Append('\x01');
        }

        if (port is > 0)
        {
            builder.Append("port=");
            builder.Append(port.Value);
            builder.Append('\x01');
        }

        builder.Append("auth=Bearer ");
        builder.Append(accessToken.Trim());
        builder.Append('\x01');
        builder.Append('\x01');

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Implements direct JWT Enhanced Authentication for MQTT 5.0 brokers expecting the raw JWT token in AuthenticationData.
/// </summary>
public sealed class JwtEnhancedAuthenticator : IEnhancedAuthSession
{
    readonly string _token;

    public JwtEnhancedAuthenticator(string token, string? methodNameOverride = null)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("JWT enhanced authentication requires a non-empty token.", nameof(token));
        }

        _token = token.Trim();
        MethodName = string.IsNullOrWhiteSpace(methodNameOverride) ? "JWT" : methodNameOverride.Trim();
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => true;

    public byte[] CreateInitialData() => Encoding.UTF8.GetBytes(_token);

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (reasonCode == MqttAuthenticateReasonCode.Success)
        {
            return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true, "JWT authentication succeeded");
        }

        return new EnhancedAuthStepResult(
            Encoding.UTF8.GetBytes(_token),
            ShouldSendResponse: true,
            IsComplete: false,
            "Sent JWT token response");
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Implements RFC 4616 SASL PLAIN Enhanced Authentication ([authzid]\0authcid\0passwd).
/// </summary>
public sealed class SaslPlainAuthenticator : IEnhancedAuthSession
{
    readonly string _authorizationId;
    readonly string _userName;
    readonly string _password;

    public SaslPlainAuthenticator(
        string userName,
        string password,
        string? authorizationId = null,
        string? methodNameOverride = null)
    {
        if (string.IsNullOrEmpty(userName))
        {
            throw new ArgumentException("SASL PLAIN authentication requires a non-empty username.", nameof(userName));
        }

        _authorizationId = authorizationId ?? string.Empty;
        _userName = userName;
        _password = password ?? string.Empty;
        MethodName = string.IsNullOrWhiteSpace(methodNameOverride) ? "PLAIN" : methodNameOverride.Trim();
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => true;

    public byte[] CreateInitialData()
    {
        var authzBytes = Encoding.UTF8.GetBytes(_authorizationId);
        var userBytes = Encoding.UTF8.GetBytes(_userName);
        var passBytes = Encoding.UTF8.GetBytes(_password);

        var result = new byte[authzBytes.Length + 1 + userBytes.Length + 1 + passBytes.Length];
        var offset = 0;
        Buffer.BlockCopy(authzBytes, 0, result, offset, authzBytes.Length);
        offset += authzBytes.Length;
        result[offset++] = 0x00;
        Buffer.BlockCopy(userBytes, 0, result, offset, userBytes.Length);
        offset += userBytes.Length;
        result[offset++] = 0x00;
        Buffer.BlockCopy(passBytes, 0, result, offset, passBytes.Length);
        return result;
    }

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (reasonCode == MqttAuthenticateReasonCode.Success)
        {
            return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true);
        }

        return new EnhancedAuthStepResult(CreateInitialData(), ShouldSendResponse: true, IsComplete: false);
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Implements RFC 4422 Appendix A SASL EXTERNAL Enhanced Authentication (typically paired with mTLS client certificates).
/// </summary>
public sealed class SaslExternalAuthenticator : IEnhancedAuthSession
{
    readonly string _authorizationId;

    public SaslExternalAuthenticator(string? authorizationId = null, string? methodNameOverride = null)
    {
        _authorizationId = authorizationId ?? string.Empty;
        MethodName = string.IsNullOrWhiteSpace(methodNameOverride) ? "EXTERNAL" : methodNameOverride.Trim();
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => true;

    public byte[] CreateInitialData() =>
        string.IsNullOrEmpty(_authorizationId)
            ? []
            : Encoding.UTF8.GetBytes(_authorizationId);

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (reasonCode == MqttAuthenticateReasonCode.Success)
        {
            return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true);
        }

        return new EnhancedAuthStepResult(CreateInitialData(), ShouldSendResponse: true, IsComplete: false);
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
    }

    public void Dispose()
    {
    }
}
