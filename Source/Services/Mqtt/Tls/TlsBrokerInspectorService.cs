using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace mqttMultimeter.Services.Mqtt.Tls;

public sealed record TlsInspectionRequest(
    string Host,
    int Port,
    SslProtocols TlsVersion,
    string? SniTargetHost,
    IReadOnlyList<string> AlpnProtocols,
    bool IgnoreCertificateErrors,
    string? PinnedSha256Fingerprint,
    IReadOnlyList<ClientCertificateConfig> ClientCertificates,
    IReadOnlyList<CaCertificateConfig> CaCertificates,
    TimeSpan Timeout);

public sealed record TlsCertificateChainEntry(
    int Index,
    string Role,
    string Subject,
    string Issuer,
    IReadOnlyList<string> SubjectAlternativeNames,
    DateTimeOffset NotBeforeUtc,
    DateTimeOffset NotAfterUtc,
    string Sha256Fingerprint,
    string KeyAlgorithm,
    string SerialNumber,
    IReadOnlyList<string> StatusMessages)
{
    public bool IsExpired => DateTimeOffset.UtcNow > NotAfterUtc;

    public bool IsNotYetValid => DateTimeOffset.UtcNow < NotBeforeUtc;

    public string SubjectAlternativeNamesDisplay =>
        SubjectAlternativeNames.Count > 0 ? string.Join(", ", SubjectAlternativeNames) : "—";

    public string ValidityDisplay =>
        $"{NotBeforeUtc:yyyy-MM-dd HH:mm 'UTC'} → {NotAfterUtc:yyyy-MM-dd HH:mm 'UTC'}";

    public string StatusDisplay =>
        StatusMessages.Count > 0 ? string.Join("; ", StatusMessages) : "OK";
}

public sealed record TlsInspectionReport(
    string Host,
    int Port,
    string EffectiveTargetHost,
    bool HandshakeSucceeded,
    string? HandshakeError,
    string NegotiatedProtocol,
    string NegotiatedCipherSuite,
    string NegotiatedAlpn,
    bool ValidationPassed,
    bool MatchedPinnedFingerprint,
    bool UsedCustomTrustChain,
    IReadOnlyList<string> ValidationErrors,
    IReadOnlyList<string> ValidationWarnings,
    string LeafSha256Fingerprint,
    IReadOnlyList<TlsCertificateChainEntry> CertificateChain);

public interface ITlsBrokerInspectorService
{
    Task<TlsInspectionReport> InspectAsync(TlsInspectionRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Performs an interactive TLS handshake against an MQTT broker to inspect its certificate chain,
/// negotiated TLS version/cipher suite, and exact validation diagnostics.
/// </summary>
public sealed class TlsBrokerInspectorService : ITlsBrokerInspectorService
{
    public async Task<TlsInspectionReport> InspectAsync(TlsInspectionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (resolvedHost, resolvedPort) = ResolveHostAndPort(request.Host, request.Port);
        var effectiveTargetHost = string.IsNullOrWhiteSpace(request.SniTargetHost)
            ? resolvedHost
            : request.SniTargetHost.Trim();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(request.Timeout > TimeSpan.Zero ? request.Timeout : TimeSpan.FromSeconds(10));

        using var loadedCerts = CertificateBundleLoader.Load(request.ClientCertificates, request.CaCertificates);

        TlsValidationResult? validationResult = null;
        var chainEntries = new List<TlsCertificateChainEntry>();
        var leafFingerprint = string.Empty;

        try
        {
            using var tcpClient = new TcpClient();
            await tcpClient.ConnectAsync(resolvedHost, resolvedPort, timeoutCts.Token).ConfigureAwait(false);

            await using var sslStream = new SslStream(
                tcpClient.GetStream(),
                leaveInnerStreamOpen: false,
                userCertificateValidationCallback: (_, cert, chain, policyErrors) =>
                {
                    validationResult = TlsCertificateValidator.Validate(
                        cert,
                        chain,
                        policyErrors,
                        effectiveTargetHost,
                        request.IgnoreCertificateErrors,
                        loadedCerts.TrustedCaCertificates,
                        request.PinnedSha256Fingerprint);

                    if (cert is not null)
                    {
                        leafFingerprint = TlsCertificateValidator.ComputeSha256Fingerprint(cert);
                        chainEntries = BuildChainEntries(cert, chain);
                    }

                    // Always allow handshake completion during inspection so negotiated protocol/cipher are reported.
                    return true;
                },
                userCertificateSelectionCallback: (_, _, localCerts, _, acceptableIssuers) =>
                    CertificateBundleLoader.SelectClientCertificate(loadedCerts, acceptableIssuers, localCerts)!);

            var protocols = request.TlsVersion == SslProtocols.None
                ? SslProtocols.Tls12 | SslProtocols.Tls13
                : request.TlsVersion;

            var authOptions = new SslClientAuthenticationOptions
            {
                TargetHost = effectiveTargetHost,
                EnabledSslProtocols = protocols,
                ClientCertificates = loadedCerts.AllClientCertificates.Count > 0 ? loadedCerts.AllClientCertificates : null
            };

            if (request.AlpnProtocols.Count > 0)
            {
                authOptions.ApplicationProtocols = request.AlpnProtocols
                    .Where(static p => !string.IsNullOrWhiteSpace(p))
                    .Select(static p => new SslApplicationProtocol(p.Trim()))
                    .ToList();
            }

            await sslStream.AuthenticateAsClientAsync(authOptions, timeoutCts.Token).ConfigureAwait(false);

            var negotiatedAlpn = sslStream.NegotiatedApplicationProtocol.Protocol.IsEmpty
                ? "None"
                : System.Text.Encoding.ASCII.GetString(sslStream.NegotiatedApplicationProtocol.Protocol.Span);

            return new TlsInspectionReport(
                Host: resolvedHost,
                Port: resolvedPort,
                EffectiveTargetHost: effectiveTargetHost,
                HandshakeSucceeded: true,
                HandshakeError: null,
                NegotiatedProtocol: sslStream.SslProtocol.ToString(),
                NegotiatedCipherSuite: sslStream.NegotiatedCipherSuite.ToString(),
                NegotiatedAlpn: negotiatedAlpn,
                ValidationPassed: validationResult?.IsValid ?? false,
                MatchedPinnedFingerprint: validationResult?.MatchedPinnedFingerprint ?? false,
                UsedCustomTrustChain: validationResult?.UsedCustomTrustChain ?? false,
                ValidationErrors: validationResult?.Errors ?? [],
                ValidationWarnings: validationResult?.Warnings ?? [],
                LeafSha256Fingerprint: leafFingerprint,
                CertificateChain: chainEntries);
        }
        catch (Exception ex)
        {
            return new TlsInspectionReport(
                Host: resolvedHost,
                Port: resolvedPort,
                EffectiveTargetHost: effectiveTargetHost,
                HandshakeSucceeded: false,
                HandshakeError: ex.Message,
                NegotiatedProtocol: "—",
                NegotiatedCipherSuite: "—",
                NegotiatedAlpn: "—",
                ValidationPassed: validationResult?.IsValid ?? false,
                MatchedPinnedFingerprint: validationResult?.MatchedPinnedFingerprint ?? false,
                UsedCustomTrustChain: validationResult?.UsedCustomTrustChain ?? false,
                ValidationErrors: validationResult?.Errors ?? [ex.Message],
                ValidationWarnings: validationResult?.Warnings ?? [],
                LeafSha256Fingerprint: leafFingerprint,
                CertificateChain: chainEntries);
        }
    }

    internal static (string Host, int Port) ResolveHostAndPort(string rawHost, int configuredPort)
    {
        var trimmed = (rawHost ?? string.Empty).Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
        {
            var port = uri.IsDefaultPort
                ? (uri.Scheme is "wss" or "https" ? 443 : uri.Scheme is "ws" or "http" ? 80 : configuredPort)
                : uri.Port;
            return (uri.Host, port > 0 ? port : 8883);
        }

        return (trimmed, configuredPort > 0 ? configuredPort : 8883);
    }

    static List<TlsCertificateChainEntry> BuildChainEntries(X509Certificate leaf, X509Chain? chain)
    {
        var entries = new List<TlsCertificateChainEntry>();

        if (chain is { ChainElements.Count: > 0 })
        {
            var count = chain.ChainElements.Count;
            for (var i = 0; i < count; i++)
            {
                var element = chain.ChainElements[i];
                var role = i == 0
                    ? "Leaf (Server)"
                    : i == count - 1 && string.Equals(element.Certificate.Subject, element.Certificate.Issuer, StringComparison.OrdinalIgnoreCase)
                        ? "Root CA"
                        : "Intermediate CA";

                var statuses = element.ChainElementStatus
                    .Where(static s => s.Status != X509ChainStatusFlags.NoError)
                    .Select(static s => $"{s.Status}: {s.StatusInformation?.Trim()}")
                    .ToList();

                entries.Add(CreateChainEntry(i, role, element.Certificate, statuses));
            }

            return entries;
        }

        var leaf2 = leaf as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(leaf.GetRawCertData());
        var ownsCopy = !ReferenceEquals(leaf2, leaf);
        try
        {
            entries.Add(CreateChainEntry(0, "Leaf (Server)", leaf2, []));
        }
        finally
        {
            if (ownsCopy)
            {
                leaf2.Dispose();
            }
        }

        return entries;
    }

    static TlsCertificateChainEntry CreateChainEntry(int index, string role, X509Certificate2 cert, IReadOnlyList<string> statusMessages)
    {
        var keyAlgo = cert.PublicKey.Oid.FriendlyName ?? cert.PublicKey.Oid.Value ?? "Unknown";
        try
        {
            using var rsa = cert.GetRSAPublicKey();
            if (rsa is not null)
            {
                keyAlgo = $"RSA {rsa.KeySize}-bit";
            }
            else
            {
                using var ecdsa = cert.GetECDsaPublicKey();
                if (ecdsa is not null)
                {
                    keyAlgo = $"ECDSA {ecdsa.KeySize}-bit";
                }
            }
        }
        catch
        {
            // Keep OID friendly name.
        }

        return new TlsCertificateChainEntry(
            Index: index,
            Role: role,
            Subject: cert.Subject,
            Issuer: cert.Issuer,
            SubjectAlternativeNames: TlsCertificateValidator.ExtractSubjectAlternativeNames(cert),
            NotBeforeUtc: new DateTimeOffset(cert.NotBefore.ToUniversalTime(), TimeSpan.Zero),
            NotAfterUtc: new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            Sha256Fingerprint: TlsCertificateValidator.ComputeSha256Fingerprint(cert),
            KeyAlgorithm: keyAlgo,
            SerialNumber: cert.SerialNumber,
            StatusMessages: statusMessages);
    }
}
