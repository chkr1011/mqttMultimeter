using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace mqttMultimeter.Services.Mqtt.Tls;

public sealed record TlsValidationResult(
    bool IsValid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    bool MatchedPinnedFingerprint,
    bool UsedCustomTrustChain);

/// <summary>
/// Validates broker TLS certificates with support for custom CA trust chains,
/// SHA-256 certificate fingerprint pinning, SNI hostname matching, and detailed diagnostics.
/// </summary>
public static class TlsCertificateValidator
{
    public static string ComputeSha256Fingerprint(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        var cert2 = certificate as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        var ownsCopy = !ReferenceEquals(cert2, certificate);
        try
        {
            var hash = cert2.GetCertHash(HashAlgorithmName.SHA256);
            return string.Join(':', hash.Select(static b => b.ToString("X2")));
        }
        finally
        {
            if (ownsCopy)
            {
                cert2.Dispose();
            }
        }
    }

    public static string NormalizeFingerprint(string? fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            return string.Empty;
        }

        return new string(fingerprint
            .Where(static c => !char.IsWhiteSpace(c) && c != ':' && c != '-')
            .Select(char.ToUpperInvariant)
            .ToArray());
    }

    public static bool IsValidSha256Fingerprint(string? fingerprint)
    {
        var normalized = NormalizeFingerprint(fingerprint);
        return normalized.Length == 64 && normalized.All(Uri.IsHexDigit);
    }

    public static TlsValidationResult Validate(
        X509Certificate? serverCertificate,
        X509Chain? serverChain,
        SslPolicyErrors sslPolicyErrors,
        string? expectedTargetHost,
        bool ignoreCertificateErrors,
        X509Certificate2Collection? customTrustChain,
        string? pinnedSha256Fingerprint)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (serverCertificate is null)
        {
            if (ignoreCertificateErrors)
            {
                warnings.Add("Broker did not present a certificate, but certificate errors are ignored.");
                return new TlsValidationResult(true, errors, warnings, false, false);
            }

            errors.Add("Broker did not present a TLS certificate.");
            return new TlsValidationResult(false, errors, warnings, false, false);
        }

        var leafCert = serverCertificate as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(serverCertificate.GetRawCertData());
        var ownsLeaf = !ReferenceEquals(leafCert, serverCertificate);

        try
        {
            // 1. SHA-256 fingerprint pinning takes precedence when configured.
            var normalizedPin = NormalizeFingerprint(pinnedSha256Fingerprint);
            if (!string.IsNullOrEmpty(normalizedPin))
            {
                if (!IsValidSha256Fingerprint(normalizedPin))
                {
                    errors.Add("Configured SHA-256 certificate pin is invalid (expected 64 hexadecimal characters).");
                    return new TlsValidationResult(false, errors, warnings, false, false);
                }

                var actualHex = NormalizeFingerprint(ComputeSha256Fingerprint(leafCert));
                var expectedBytes = Convert.FromHexString(normalizedPin);
                var actualBytes = Convert.FromHexString(actualHex);

                if (CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
                {
                    return new TlsValidationResult(true, errors, warnings, MatchedPinnedFingerprint: true, UsedCustomTrustChain: false);
                }

                errors.Add($"Broker certificate SHA-256 fingerprint ({FormatColonHex(actualHex)}) does not match pinned fingerprint ({FormatColonHex(normalizedPin)}).");
                if (ignoreCertificateErrors)
                {
                    warnings.Add("Fingerprint mismatch was overridden because 'Ignore certificate errors' is enabled.");
                    return new TlsValidationResult(true, errors, warnings, MatchedPinnedFingerprint: false, UsedCustomTrustChain: false);
                }

                return new TlsValidationResult(false, errors, warnings, MatchedPinnedFingerprint: false, UsedCustomTrustChain: false);
            }

            // 2. Ignore certificate errors bypasses CA & hostname checks (but still records warnings for diagnostics).
            if (ignoreCertificateErrors)
            {
                if (sslPolicyErrors != SslPolicyErrors.None)
                {
                    warnings.Add($"TLS validation errors ignored: {DescribeSslPolicyErrors(sslPolicyErrors, serverChain)}.");
                }

                return new TlsValidationResult(true, errors, warnings, false, false);
            }

            // 3. Custom CA trust chain validation (without disabling validation globally).
            if (customTrustChain is { Count: > 0 })
            {
                return ValidateWithCustomTrustChain(leafCert, serverChain, customTrustChain, expectedTargetHost);
            }

            // 4. Default OS trust store validation.
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return new TlsValidationResult(true, errors, warnings, false, false);
            }

            CollectSystemPolicyErrors(sslPolicyErrors, serverChain, expectedTargetHost, errors);
            return new TlsValidationResult(false, errors, warnings, false, false);
        }
        finally
        {
            if (ownsLeaf)
            {
                leafCert.Dispose();
            }
        }
    }

    static TlsValidationResult ValidateWithCustomTrustChain(
        X509Certificate2 leafCert,
        X509Chain? serverChain,
        X509Certificate2Collection customTrustChain,
        string? expectedTargetHost)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;

        foreach (var caCert in customTrustChain)
        {
            chain.ChainPolicy.CustomTrustStore.Add(caCert);
            chain.ChainPolicy.ExtraStore.Add(caCert);
        }

        if (serverChain is not null)
        {
            foreach (var element in serverChain.ChainElements)
            {
                if (!string.Equals(element.Certificate.Thumbprint, leafCert.Thumbprint, StringComparison.OrdinalIgnoreCase))
                {
                    chain.ChainPolicy.ExtraStore.Add(element.Certificate);
                }
            }
        }

        var chainValid = chain.Build(leafCert);
        if (!chainValid)
        {
            foreach (var status in chain.ChainStatus)
            {
                if (status.Status == X509ChainStatusFlags.NoError)
                {
                    continue;
                }

                errors.Add($"{status.Status}: {status.StatusInformation?.Trim()}");
            }

            if (errors.Count == 0)
            {
                errors.Add("Broker certificate could not be validated against the configured custom CA trust chain.");
            }
        }

        if (!string.IsNullOrWhiteSpace(expectedTargetHost) && !MatchesHostname(leafCert, expectedTargetHost.Trim()))
        {
            errors.Add($"Hostname mismatch: certificate is not valid for '{expectedTargetHost.Trim()}'.");
        }

        return new TlsValidationResult(errors.Count == 0, errors, warnings, MatchedPinnedFingerprint: false, UsedCustomTrustChain: true);
    }

    static void CollectSystemPolicyErrors(
        SslPolicyErrors sslPolicyErrors,
        X509Chain? chain,
        string? expectedTargetHost,
        List<string> errors)
    {
        if (sslPolicyErrors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable))
        {
            errors.Add("Remote certificate not available.");
        }

        if (sslPolicyErrors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch))
        {
            errors.Add(string.IsNullOrWhiteSpace(expectedTargetHost)
                ? "Certificate hostname mismatch."
                : $"Hostname mismatch: certificate is not valid for '{expectedTargetHost.Trim()}'.");
        }

        if (sslPolicyErrors.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors))
        {
            var addedChainError = false;
            if (chain is not null)
            {
                foreach (var status in chain.ChainStatus)
                {
                    if (status.Status == X509ChainStatusFlags.NoError)
                    {
                        continue;
                    }

                    errors.Add($"{status.Status}: {status.StatusInformation?.Trim()}");
                    addedChainError = true;
                }
            }

            if (!addedChainError)
            {
                errors.Add("Certificate chain validation failed (untrusted root or invalid chain).");
            }
        }
    }

    static string DescribeSslPolicyErrors(SslPolicyErrors sslPolicyErrors, X509Chain? chain)
    {
        var list = new List<string>();
        CollectSystemPolicyErrors(sslPolicyErrors, chain, null, list);
        return list.Count > 0 ? string.Join("; ", list) : sslPolicyErrors.ToString();
    }

    public static bool MatchesHostname(X509Certificate2 certificate, string targetHost)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (string.IsNullOrWhiteSpace(targetHost))
        {
            return false;
        }

        var normalizedHost = targetHost.Trim().Trim('[', ']');
        var isIpAddress = IPAddress.TryParse(normalizedHost, out var targetIp);

        var hasSanExtension = false;
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509SubjectAlternativeNameExtension san)
            {
                hasSanExtension = true;

                if (isIpAddress)
                {
                    foreach (var ip in san.EnumerateIPAddresses())
                    {
                        if (ip.Equals(targetIp))
                        {
                            return true;
                        }
                    }
                }
                else
                {
                    foreach (var dnsName in san.EnumerateDnsNames())
                    {
                        if (MatchesDnsPattern(dnsName, normalizedHost))
                        {
                            return true;
                        }
                    }
                }
            }
        }

        if (hasSanExtension)
        {
            // Per RFC 6125, when SAN extension is present, CN must not be used as fallback.
            return false;
        }

        var commonName = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        if (string.IsNullOrWhiteSpace(commonName))
        {
            return false;
        }

        return isIpAddress
            ? IPAddress.TryParse(commonName, out var cnIp) && cnIp.Equals(targetIp)
            : MatchesDnsPattern(commonName, normalizedHost);
    }

    public static IReadOnlyList<string> ExtractSubjectAlternativeNames(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        var sans = new List<string>();
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509SubjectAlternativeNameExtension san)
            {
                foreach (var dns in san.EnumerateDnsNames())
                {
                    sans.Add($"DNS:{dns}");
                }

                foreach (var ip in san.EnumerateIPAddresses())
                {
                    sans.Add($"IP:{ip}");
                }
            }
        }

        return sans;
    }

    internal static bool MatchesDnsPattern(string pattern, string host)
    {
        pattern = pattern.Trim().TrimEnd('.');
        host = host.Trim().TrimEnd('.');

        if (string.Equals(pattern, host, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Single-label wildcard match (*.example.com matches a.example.com, not example.com or a.b.example.com).
        if (pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            var suffix = pattern[1..]; // ".example.com"
            if (host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && host.Length > suffix.Length)
            {
                var prefix = host[..^suffix.Length];
                return !prefix.Contains('.');
            }
        }

        return false;
    }

    static string FormatColonHex(string hex)
    {
        var pairs = new string[hex.Length / 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            pairs[i] = hex.Substring(i * 2, 2);
        }

        return string.Join(':', pairs);
    }
}
