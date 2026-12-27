using System.Globalization;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt.Auth;

/// <summary>
/// Implements RFC 5802 / RFC 7677 Salted Challenge Response Authentication Mechanism (SCRAM)
/// for MQTT 5.0 Enhanced Authentication (SCRAM-SHA-1, SCRAM-SHA-256, SCRAM-SHA-512).
/// </summary>
public sealed class ScramAuthenticator : IEnhancedAuthSession
{
    const int MaxIterationCount = 1_000_000;
    const int DefaultNonceByteLength = 24;

    readonly HashAlgorithmName _hashAlgorithm;
    readonly int _hashLength;
    readonly string _userName;
    readonly string _password;
    readonly string _authorizationId;
    readonly Func<string> _nonceGenerator;

    string? _gs2Header;
    string? _clientNonce;
    string? _clientFirstMessageBare;
    byte[]? _expectedServerSignature;
    bool _serverSignatureVerified;
    ScramState _state = ScramState.Initial;

    public ScramAuthenticator(
        HashAlgorithmName hashAlgorithm,
        string userName,
        string password,
        string? authorizationId = null,
        string? methodNameOverride = null,
        Func<string>? nonceGenerator = null)
    {
        if (string.IsNullOrEmpty(userName))
        {
            throw new ArgumentException("SCRAM authentication requires a non-empty username.", nameof(userName));
        }

        _hashAlgorithm = hashAlgorithm;
        (_hashLength, MethodName) = hashAlgorithm.Name switch
        {
            "SHA1" => (20, string.IsNullOrWhiteSpace(methodNameOverride) ? "SCRAM-SHA-1" : methodNameOverride.Trim()),
            "SHA256" => (32, string.IsNullOrWhiteSpace(methodNameOverride) ? "SCRAM-SHA-256" : methodNameOverride.Trim()),
            "SHA512" => (64, string.IsNullOrWhiteSpace(methodNameOverride) ? "SCRAM-SHA-512" : methodNameOverride.Trim()),
            _ => throw new NotSupportedException($"Unsupported SCRAM hash algorithm '{hashAlgorithm.Name}'.")
        };

        _userName = userName.Normalize(NormalizationForm.FormKC);
        _password = (password ?? string.Empty).Normalize(NormalizationForm.FormKC);
        _authorizationId = (authorizationId ?? string.Empty).Normalize(NormalizationForm.FormKC);
        _nonceGenerator = nonceGenerator ?? GenerateClientNonce;
    }

    public string MethodName { get; }

    public bool SendInitialDataInConnect => true;

    public bool IsServerSignatureVerified => _serverSignatureVerified;

    public byte[] CreateInitialData()
    {
        if (_state != ScramState.Initial)
        {
            throw new InvalidOperationException("SCRAM client-first message has already been generated.");
        }

        _gs2Header = BuildGs2Header(_authorizationId);
        _clientNonce = _nonceGenerator();
        if (string.IsNullOrEmpty(_clientNonce) || _clientNonce.Contains(','))
        {
            throw new InvalidOperationException("SCRAM client nonce must be non-empty and must not contain commas.");
        }

        var escapedUser = EscapeSaslName(_userName);
        _clientFirstMessageBare = $"n={escapedUser},r={_clientNonce}";
        var clientFirstMessage = $"{_gs2Header}{_clientFirstMessageBare}";

        _state = ScramState.WaitingForServerFirst;
        return Encoding.UTF8.GetBytes(clientFirstMessage);
    }

    public EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString)
    {
        var message = Encoding.UTF8.GetString(serverData);

        if (_state == ScramState.Initial)
        {
            // Some brokers initiate SCRAM via an empty server AUTH challenge rather than reading CONNECT data.
            if (serverData.IsEmpty)
            {
                var initial = CreateInitialData();
                return new EnhancedAuthStepResult(initial, ShouldSendResponse: true, IsComplete: false, "Sent SCRAM client-first message");
            }

            throw new AuthenticationException("Received unexpected SCRAM challenge before client-first message was sent.");
        }

        if (_state == ScramState.WaitingForServerFirst)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                throw new AuthenticationException($"Broker returned empty SCRAM server-first challenge ({reasonString ?? reasonCode.ToString()}).");
            }

            var clientFinalBytes = HandleServerFirstMessage(message);
            _state = ScramState.WaitingForServerFinal;
            return new EnhancedAuthStepResult(clientFinalBytes, ShouldSendResponse: true, IsComplete: false, "Sent SCRAM client-final proof");
        }

        if (_state == ScramState.WaitingForServerFinal)
        {
            VerifyServerFinalMessage(message);
            _state = ScramState.Completed;
            return new EnhancedAuthStepResult(null, ShouldSendResponse: false, IsComplete: true, "Verified SCRAM server signature");
        }

        throw new AuthenticationException($"Unexpected SCRAM AUTH packet in state '{_state}'.");
    }

    public void VerifyConnectResult(MqttClientConnectResult connectResult)
    {
        ArgumentNullException.ThrowIfNull(connectResult);

        if (connectResult.ResultCode != MqttClientConnectResultCode.Success)
        {
            return;
        }

        if (_serverSignatureVerified)
        {
            return;
        }

        if (_state != ScramState.WaitingForServerFinal)
        {
            throw new AuthenticationException(
                $"SCRAM authentication did not complete challenge-response exchange (current state: {_state}).");
        }

        if (connectResult.AuthenticationData is null || connectResult.AuthenticationData.Length == 0)
        {
            throw new AuthenticationException(
                "Broker accepted CONNACK without returning the required SCRAM server-final signature (v=...).");
        }

        var serverFinalMessage = Encoding.UTF8.GetString(connectResult.AuthenticationData);
        VerifyServerFinalMessage(serverFinalMessage);
        _state = ScramState.Completed;
    }

    public void Dispose()
    {
        if (_expectedServerSignature is not null)
        {
            CryptographicOperations.ZeroMemory(_expectedServerSignature);
            _expectedServerSignature = null;
        }
    }

    internal static string EscapeSaslName(string value) =>
        value.Replace("=", "=3D", StringComparison.Ordinal)
             .Replace(",", "=2C", StringComparison.Ordinal);

    internal static string BuildGs2Header(string? authorizationId) =>
        string.IsNullOrEmpty(authorizationId)
            ? "n,,"
            : $"n,a={EscapeSaslName(authorizationId)},";

    byte[] HandleServerFirstMessage(string serverFirstMessage)
    {
        var attributes = ParseAttributes(serverFirstMessage);

        if (attributes.ContainsKey("m"))
        {
            throw new AuthenticationException("Broker sent a mandatory SCRAM extension ('m=') that is not supported.");
        }

        if (attributes.TryGetValue("e", out var serverError))
        {
            throw new AuthenticationException($"SCRAM authentication error from broker: {serverError}");
        }

        if (!attributes.TryGetValue("r", out var combinedNonce) || string.IsNullOrEmpty(combinedNonce))
        {
            throw new AuthenticationException("SCRAM server-first message is missing the nonce attribute ('r=').");
        }

        if (!combinedNonce.StartsWith(_clientNonce!, StringComparison.Ordinal) || combinedNonce.Length <= _clientNonce!.Length)
        {
            throw new AuthenticationException("SCRAM server nonce does not extend the client nonce.");
        }

        if (!attributes.TryGetValue("s", out var saltBase64) || string.IsNullOrEmpty(saltBase64))
        {
            throw new AuthenticationException("SCRAM server-first message is missing the salt attribute ('s=').");
        }

        byte[] salt;
        try
        {
            salt = Convert.FromBase64String(saltBase64);
        }
        catch (FormatException ex)
        {
            throw new AuthenticationException("SCRAM server-first message contains an invalid Base64 salt.", ex);
        }

        if (!attributes.TryGetValue("i", out var iterationText) ||
            !int.TryParse(iterationText, NumberStyles.None, CultureInfo.InvariantCulture, out var iterationCount) ||
            iterationCount < 1 ||
            iterationCount > MaxIterationCount)
        {
            throw new AuthenticationException(
                $"SCRAM server-first message contains an invalid iteration count ('{iterationText ?? "<missing>"}').");
        }

        var passwordBytes = Encoding.UTF8.GetBytes(_password);
        byte[]? saltedPassword = null;
        byte[]? clientKey = null;
        byte[]? storedKey = null;
        byte[]? clientSignature = null;
        byte[]? clientProof = null;
        byte[]? serverKey = null;

        try
        {
            saltedPassword = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterationCount, _hashAlgorithm, _hashLength);
            clientKey = ComputeHmac(saltedPassword, "Client Key"u8);
            storedKey = ComputeHash(clientKey);

            var channelBindingBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(_gs2Header!));
            var clientFinalWithoutProof = $"c={channelBindingBase64},r={combinedNonce}";
            var authMessage = $"{_clientFirstMessageBare},{serverFirstMessage},{clientFinalWithoutProof}";
            var authMessageBytes = Encoding.UTF8.GetBytes(authMessage);

            clientSignature = ComputeHmac(storedKey, authMessageBytes);
            clientProof = new byte[_hashLength];
            for (var i = 0; i < _hashLength; i++)
            {
                clientProof[i] = (byte)(clientKey[i] ^ clientSignature[i]);
            }

            serverKey = ComputeHmac(saltedPassword, "Server Key"u8);
            _expectedServerSignature = ComputeHmac(serverKey, authMessageBytes);

            var clientFinalMessage = $"{clientFinalWithoutProof},p={Convert.ToBase64String(clientProof)}";
            return Encoding.UTF8.GetBytes(clientFinalMessage);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (saltedPassword is not null) CryptographicOperations.ZeroMemory(saltedPassword);
            if (clientKey is not null) CryptographicOperations.ZeroMemory(clientKey);
            if (storedKey is not null) CryptographicOperations.ZeroMemory(storedKey);
            if (clientSignature is not null) CryptographicOperations.ZeroMemory(clientSignature);
            if (clientProof is not null) CryptographicOperations.ZeroMemory(clientProof);
            if (serverKey is not null) CryptographicOperations.ZeroMemory(serverKey);
        }
    }

    void VerifyServerFinalMessage(string serverFinalMessage)
    {
        var attributes = ParseAttributes(serverFinalMessage);

        if (attributes.TryGetValue("e", out var serverError))
        {
            throw new AuthenticationException($"SCRAM authentication rejected by broker: {serverError}");
        }

        if (!attributes.TryGetValue("v", out var serverVerifierBase64) || string.IsNullOrEmpty(serverVerifierBase64))
        {
            throw new AuthenticationException("SCRAM server-final message is missing the server signature ('v=').");
        }

        byte[] actualServerSignature;
        try
        {
            actualServerSignature = Convert.FromBase64String(serverVerifierBase64);
        }
        catch (FormatException ex)
        {
            throw new AuthenticationException("SCRAM server-final message contains an invalid Base64 server signature.", ex);
        }

        if (_expectedServerSignature is null ||
            actualServerSignature.Length != _expectedServerSignature.Length ||
            !CryptographicOperations.FixedTimeEquals(actualServerSignature, _expectedServerSignature))
        {
            throw new AuthenticationException(
                "SCRAM server signature verification failed. The broker signature did not match the expected mutual authentication proof.");
        }

        _serverSignatureVerified = true;
    }

    byte[] ComputeHmac(byte[] key, ReadOnlySpan<byte> data)
    {
        if (_hashAlgorithm == HashAlgorithmName.SHA256)
        {
            return HMACSHA256.HashData(key, data);
        }

        if (_hashAlgorithm == HashAlgorithmName.SHA512)
        {
            return HMACSHA512.HashData(key, data);
        }

        if (_hashAlgorithm == HashAlgorithmName.SHA1)
        {
            return HMACSHA1.HashData(key, data);
        }

        throw new NotSupportedException($"Unsupported SCRAM hash algorithm '{_hashAlgorithm.Name}'.");
    }

    byte[] ComputeHash(ReadOnlySpan<byte> data)
    {
        if (_hashAlgorithm == HashAlgorithmName.SHA256)
        {
            return SHA256.HashData(data);
        }

        if (_hashAlgorithm == HashAlgorithmName.SHA512)
        {
            return SHA512.HashData(data);
        }

        if (_hashAlgorithm == HashAlgorithmName.SHA1)
        {
            return SHA1.HashData(data);
        }

        throw new NotSupportedException($"Unsupported SCRAM hash algorithm '{_hashAlgorithm.Name}'.");
    }

    static Dictionary<string, string> ParseAttributes(string message)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = message.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var equalsIndex = part.IndexOf('=');
            if (equalsIndex <= 0)
            {
                continue;
            }

            var key = part[..equalsIndex];
            var value = part[(equalsIndex + 1)..];
            result[key] = value;
        }

        return result;
    }

    static string GenerateClientNonce()
    {
        Span<byte> bytes = stackalloc byte[DefaultNonceByteLength];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes);
    }

    enum ScramState
    {
        Initial,
        WaitingForServerFirst,
        WaitingForServerFinal,
        Completed
    }
}
