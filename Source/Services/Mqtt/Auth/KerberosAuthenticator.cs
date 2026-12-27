using System.Buffers;
using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt.Auth;

public sealed record KerberosAuthOptions(
    string ServicePrincipalName,
    string? AuthorizationId = null,
    string? UserName = null,
    string? Password = null,
    string? Domain = null,
    bool RequireMutualAuthentication = true,
    bool SendInitialTokenInConnect = false,
    string? MethodNameOverride = null,
    string SecurityPackage = "Kerberos");

public interface INegotiateAuthContext : IDisposable
{
    bool IsAuthenticated { get; }

    bool IsMutuallyAuthenticated { get; }

    (byte[]? OutgoingBlob, NegotiateAuthenticationStatusCode StatusCode) GetOutgoingBlob(ReadOnlySpan<byte> incomingBlob);

    byte[] Unwrap(ReadOnlySpan<byte> wrappedData);

    byte[] Wrap(ReadOnlySpan<byte> plaintext, bool requestEncryption);
}

public sealed class SystemNegotiateAuthContext : INegotiateAuthContext
{
    readonly NegotiateAuthentication _negotiate;

    public SystemNegotiateAuthContext(KerberosAuthOptions options, ProtectionLevel protectionLevel)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.ServicePrincipalName))
        {
            throw new ArgumentException("Kerberos authentication requires a Service Principal Name (e.g. mqtt/broker.example.com).", nameof(options));
        }

        var credential = string.IsNullOrWhiteSpace(options.UserName)
            ? CredentialCache.DefaultNetworkCredentials
            : new NetworkCredential(options.UserName, options.Password ?? string.Empty, options.Domain ?? string.Empty);

        var clientOptions = new NegotiateAuthenticationClientOptions
        {
            Package = string.IsNullOrWhiteSpace(options.SecurityPackage) ? "Kerberos" : options.SecurityPackage.Trim(),
            TargetName = options.ServicePrincipalName.Trim(),
            Credential = credential,
            RequireMutualAuthentication = options.RequireMutualAuthentication,
            RequiredProtectionLevel = protectionLevel
        };

        try
        {
            _negotiate = new NegotiateAuthentication(clientOptions);
        }
        catch (PlatformNotSupportedException ex)
        {
            throw new AuthenticationException(
                "Kerberos/GSSAPI authentication is not available on this platform. Ensure Kerberos libraries (e.g. libgssapi_krb5 on Linux) are installed.",
                ex);
        }
    }

    public bool IsAuthenticated => _negotiate.IsAuthenticated;

    public bool IsMutuallyAuthenticated => _negotiate.IsMutuallyAuthenticated;

    public (byte[]? OutgoingBlob, NegotiateAuthenticationStatusCode StatusCode) GetOutgoingBlob(ReadOnlySpan<byte> incomingBlob)
    {
        var outgoing = _negotiate.GetOutgoingBlob(incomingBlob, out var statusCode);
        return (outgoing, statusCode);
    }

    public byte[] Unwrap(ReadOnlySpan<byte> wrappedData)
    {
        var output = new ArrayBufferWriter<byte>();
        var status = _negotiate.Unwrap(wrappedData, output, out _);
        if (status != NegotiateAuthenticationStatusCode.Completed)
        {
            throw new AuthenticationException($"Kerberos GSSAPI unwrap failed with status '{status}'.");
        }

        return output.WrittenSpan.ToArray();
    }

    public byte[] Wrap(ReadOnlySpan<byte> plaintext, bool requestEncryption)
    {
        var output = new ArrayBufferWriter<byte>();
        var status = _negotiate.Wrap(plaintext, output, requestEncryption, out _);
        if (status != NegotiateAuthenticationStatusCode.Completed)
        {
            throw new AuthenticationException($"Kerberos GSSAPI wrap failed with status '{status}'.");
        }

        return output.WrittenSpan.ToArray();
    }

    public void Dispose()
    {
        _negotiate.Dispose();
    }
}

/// <summary>
/// Implements RFC 5801 GS2-KRB5 Kerberos Enhanced Authentication as described in
/// MQTT 5.0 Specification Section 4.12 (non-normative Kerberos authentication example).
/// </summary>
public sealed class KerberosGs2Authenticator : IEnhancedAuthSession
{
    readonly KerberosAuthOptions _options;
    readonly INegotiateAuthContext _context;
    readonly string _gs2Header;
    bool _initialTokenSent;

    public KerberosGs2Authenticator(
        KerberosAuthOptions options,
        Func<KerberosAuthOptions, ProtectionLevel, INegotiateAuthContext>? contextFactory = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        MethodName = string.IsNullOrWhiteSpace(options.MethodNameOverride)
            ? "GS2-KRB5"
            : options.MethodNameOverride.Trim();
        _gs2Header = ScramAuthenticator.BuildGs2Header(options.AuthorizationId);
        _context = (contextFactory ?? ((o, p) => new SystemNegotiateAuthContext(o, p)))(options, ProtectionLevel.None);
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => _options.SendInitialTokenInConnect;

    public byte[]? CreateInitialData()
    {
        if (!SendInitialDataInConnect)
        {
            return null;
        }

        return CreateGs2InitialToken();
    }

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (!_initialTokenSent)
        {
            // MQTT 5.0 §4.12 flow: Client sent CONNECT(Method="GS2-KRB5"), server replied with AUTH(0x18) requesting initial context token.
            var initialToken = CreateGs2InitialToken();
            return new EnhancedAuthStepResult(initialToken, ShouldSendResponse: true, IsComplete: false, "Sent GS2-KRB5 initial context token");
        }

        var (outgoingBlob, statusCode) = _context.GetOutgoingBlob(serverData);
        ThrowOnNegotiateFailure(statusCode, _options.ServicePrincipalName);

        if (statusCode == NegotiateAuthenticationStatusCode.ContinueNeeded)
        {
            return new EnhancedAuthStepResult(
                outgoingBlob ?? [],
                ShouldSendResponse: true,
                IsComplete: false,
                "Sent GS2-KRB5 continuation context token");
        }

        // Completed:
        if (outgoingBlob is { Length: > 0 })
        {
            return new EnhancedAuthStepResult(
                outgoingBlob,
                ShouldSendResponse: true,
                IsComplete: true,
                "Sent final GS2-KRB5 context token");
        }

        // Per MQTT 5.0 §4.12 Kerberos example: if server sent AUTH(ContinueAuthentication) with a reply context token
        // and the client verified it with no further token bytes, acknowledge with an empty AUTH(ContinueAuthentication)
        // so the broker can finish with CONNACK(Success).
        if (reasonCode == MqttAuthenticateReasonCode.ContinueAuthentication)
        {
            return new EnhancedAuthStepResult(
                [],
                ShouldSendResponse: true,
                IsComplete: true,
                "Completed GS2-KRB5 mutual authentication");
        }

        return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true, "GS2-KRB5 authentication completed");
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
        ArgumentNullException.ThrowIfNull(connectResult);

        if (connectResult.ResultCode != MqttClientConnectResultCode.Success)
        {
            return;
        }

        if (!_context.IsAuthenticated && connectResult.AuthenticationData is { Length: > 0 })
        {
            var (_, statusCode) = _context.GetOutgoingBlob(connectResult.AuthenticationData);
            ThrowOnNegotiateFailure(statusCode, _options.ServicePrincipalName);
        }

        if (_options.RequireMutualAuthentication && _context.IsAuthenticated && !_context.IsMutuallyAuthenticated)
        {
            throw new AuthenticationException(
                "Kerberos mutual authentication was required, but the broker did not complete mutual authentication.");
        }
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    byte[] CreateGs2InitialToken()
    {
        var (rawInitialToken, statusCode) = _context.GetOutgoingBlob(ReadOnlySpan<byte>.Empty);
        ThrowOnNegotiateFailure(statusCode, _options.ServicePrincipalName);

        if (rawInitialToken is null || rawInitialToken.Length == 0)
        {
            throw new AuthenticationException("Kerberos context did not produce an initial authentication token.");
        }

        _initialTokenSent = true;
        return WrapGs2InitialToken(_gs2Header, rawInitialToken);
    }

    /// <summary>
    /// Formats a GS2 initial context token per RFC 5801 Section 5.1:
    /// prepends the GS2 header (e.g. "n,,") to the inner mechanism token with the outer
    /// GSS-API ASN.1 APPLICATION 0 (0x60) + OID header stripped if present.
    /// </summary>
    internal static byte[] WrapGs2InitialToken(string gs2Header, ReadOnlySpan<byte> gssInitialToken)
    {
        var innerToken = StripGssApiAsn1Header(gssInitialToken);
        var headerBytes = Encoding.UTF8.GetBytes(gs2Header);
        var result = new byte[headerBytes.Length + innerToken.Length];
        Buffer.BlockCopy(headerBytes, 0, result, 0, headerBytes.Length);
        innerToken.CopyTo(result.AsSpan(headerBytes.Length));
        return result;
    }

    /// <summary>
    /// Strips RFC 2743 Section 3.1 outer GSS-API initial token framing (0x60 &lt;len&gt; 0x06 &lt;oidLen&gt; &lt;oid&gt;)
    /// when present; otherwise returns the token untouched.
    /// </summary>
    internal static ReadOnlySpan<byte> StripGssApiAsn1Header(ReadOnlySpan<byte> token)
    {
        if (token.Length < 4 || token[0] != 0x60)
        {
            return token;
        }

        var offset = 1;
        if (!TryReadDerLength(token, ref offset, out var appContentLength))
        {
            return token;
        }

        if (offset + appContentLength > token.Length || offset >= token.Length || token[offset] != 0x06)
        {
            return token;
        }

        offset++;
        if (!TryReadDerLength(token, ref offset, out var oidLength))
        {
            return token;
        }

        if (offset + oidLength > token.Length)
        {
            return token;
        }

        offset += oidLength;
        return token[offset..];
    }

    static bool TryReadDerLength(ReadOnlySpan<byte> data, ref int offset, out int length)
    {
        length = 0;
        if (offset >= data.Length)
        {
            return false;
        }

        var first = data[offset++];
        if ((first & 0x80) == 0)
        {
            length = first;
            return true;
        }

        var numOctets = first & 0x7F;
        if (numOctets == 0 || numOctets > 4 || offset + numOctets > data.Length)
        {
            return false;
        }

        for (var i = 0; i < numOctets; i++)
        {
            length = (length << 8) | data[offset++];
        }

        return true;
    }

    internal static void ThrowOnNegotiateFailure(NegotiateAuthenticationStatusCode statusCode, string spn)
    {
        if (statusCode is NegotiateAuthenticationStatusCode.Completed or NegotiateAuthenticationStatusCode.ContinueNeeded)
        {
            return;
        }

        var hint = statusCode switch
        {
            NegotiateAuthenticationStatusCode.TargetUnknown =>
                $"Kerberos Service Principal Name '{spn}' was not found in the KDC. Verify the SPN (e.g. mqtt/broker.example.com).",
            NegotiateAuthenticationStatusCode.UnknownCredentials or NegotiateAuthenticationStatusCode.InvalidCredentials =>
                "Kerberos credentials are missing or invalid. Run 'kinit' (Linux/macOS) or provide valid domain credentials.",
            NegotiateAuthenticationStatusCode.CredentialsExpired =>
                "Kerberos ticket (TGT) has expired. Renew your ticket (e.g. via 'kinit') and try again.",
            NegotiateAuthenticationStatusCode.Unsupported =>
                "Kerberos security package is not supported or libgssapi_krb5 is not installed on this machine.",
            _ => $"Kerberos authentication failed with status '{statusCode}'."
        };

        throw new AuthenticationException(hint);
    }
}

/// <summary>
/// Implements RFC 4752 SASL GSSAPI (Kerberos V5) Enhanced Authentication for MQTT 5.0,
/// including context establishment and RFC 4752 Section 3.1 security-layer negotiation.
/// </summary>
public sealed class KerberosGssapiAuthenticator : IEnhancedAuthSession
{
    const byte NoSecurityLayerMask = 0x01;

    readonly KerberosAuthOptions _options;
    readonly INegotiateAuthContext _context;
    GssapiState _state = GssapiState.Initial;

    public KerberosGssapiAuthenticator(
        KerberosAuthOptions options,
        Func<KerberosAuthOptions, ProtectionLevel, INegotiateAuthContext>? contextFactory = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        MethodName = string.IsNullOrWhiteSpace(options.MethodNameOverride)
            ? "GSSAPI"
            : options.MethodNameOverride.Trim();
        _context = (contextFactory ?? ((o, p) => new SystemNegotiateAuthContext(o, p)))(options, ProtectionLevel.Sign);
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => _options.SendInitialTokenInConnect;

    public byte[]? CreateInitialData()
    {
        if (!SendInitialDataInConnect)
        {
            return null;
        }

        return CreateInitialGssToken();
    }

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        if (_state == GssapiState.Initial)
        {
            var initialToken = CreateInitialGssToken();
            return new EnhancedAuthStepResult(initialToken, ShouldSendResponse: true, IsComplete: false, "Sent GSSAPI initial context token");
        }

        if (_state == GssapiState.EstablishingContext)
        {
            var (outgoingBlob, statusCode) = _context.GetOutgoingBlob(serverData);
            KerberosGs2Authenticator.ThrowOnNegotiateFailure(statusCode, _options.ServicePrincipalName);

            if (statusCode == NegotiateAuthenticationStatusCode.ContinueNeeded)
            {
                return new EnhancedAuthStepResult(
                    outgoingBlob ?? [],
                    ShouldSendResponse: true,
                    IsComplete: false,
                    "Sent GSSAPI context continuation token");
            }

            _state = GssapiState.WaitingForSecurityLayerChallenge;
            return new EnhancedAuthStepResult(
                outgoingBlob ?? [],
                ShouldSendResponse: true,
                IsComplete: false,
                "Completed GSSAPI context establishment");
        }

        if (_state == GssapiState.WaitingForSecurityLayerChallenge)
        {
            var wrappedResponse = HandleSecurityLayerNegotiation(serverData);
            _state = GssapiState.Completed;
            return new EnhancedAuthStepResult(
                wrappedResponse,
                ShouldSendResponse: true,
                IsComplete: true,
                "Sent GSSAPI security layer negotiation response");
        }

        return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true);
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
        ArgumentNullException.ThrowIfNull(connectResult);

        if (connectResult.ResultCode != MqttClientConnectResultCode.Success)
        {
            return;
        }

        if (_options.RequireMutualAuthentication && _context.IsAuthenticated && !_context.IsMutuallyAuthenticated)
        {
            throw new AuthenticationException(
                "Kerberos GSSAPI mutual authentication was required, but the broker did not complete mutual authentication.");
        }
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    byte[] CreateInitialGssToken()
    {
        var (outgoingBlob, statusCode) = _context.GetOutgoingBlob(ReadOnlySpan<byte>.Empty);
        KerberosGs2Authenticator.ThrowOnNegotiateFailure(statusCode, _options.ServicePrincipalName);

        if (outgoingBlob is null || outgoingBlob.Length == 0)
        {
            throw new AuthenticationException("Kerberos GSSAPI context did not produce an initial token.");
        }

        _state = statusCode == NegotiateAuthenticationStatusCode.Completed
            ? GssapiState.WaitingForSecurityLayerChallenge
            : GssapiState.EstablishingContext;

        return outgoingBlob;
    }

    byte[] HandleSecurityLayerNegotiation(ReadOnlySpan<byte> wrappedServerChallenge)
    {
        if (wrappedServerChallenge.IsEmpty)
        {
            throw new AuthenticationException("Broker sent an empty GSSAPI security-layer challenge.");
        }

        var unwrapped = _context.Unwrap(wrappedServerChallenge);
        if (unwrapped.Length < 4)
        {
            throw new AuthenticationException("GSSAPI security-layer challenge must be at least 4 bytes.");
        }

        var supportedLayers = unwrapped[0];
        if ((supportedLayers & NoSecurityLayerMask) == 0)
        {
            throw new AuthenticationException(
                $"Broker GSSAPI security-layer mask (0x{supportedLayers:X2}) does not permit no-SASL-layer mode (0x01).");
        }

        var authzidBytes = string.IsNullOrEmpty(_options.AuthorizationId)
            ? []
            : Encoding.UTF8.GetBytes(_options.AuthorizationId);

        var response = new byte[4 + authzidBytes.Length];
        response[0] = NoSecurityLayerMask;
        response[1] = 0x00;
        response[2] = 0x00;
        response[3] = 0x00;
        if (authzidBytes.Length > 0)
        {
            Buffer.BlockCopy(authzidBytes, 0, response, 4, authzidBytes.Length);
        }

        return _context.Wrap(response, requestEncryption: false);
    }

    enum GssapiState
    {
        Initial,
        EstablishingContext,
        WaitingForSecurityLayerChallenge,
        Completed
    }
}
