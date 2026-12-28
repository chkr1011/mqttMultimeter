using System.Security.Cryptography.X509Certificates;

namespace mqttMultimeter.Services.Mqtt.Tls;

public enum ClientCertificateSourceType
{
    Pkcs12File = 0,
    PemFile = 1,
    PemInline = 2,
    OsCertificateStore = 3
}

public enum CaCertificateSourceType
{
    File = 0,
    InlinePem = 1
}

public sealed record ClientCertificateConfig(
    Guid Id,
    string DisplayName,
    ClientCertificateSourceType SourceType,
    string CertificatePath,
    string PrivateKeyPath,
    string ChainPath,
    string CertificatePem,
    string PrivateKeyPem,
    string Password,
    StoreLocation StoreLocation,
    string StoreThumbprint,
    bool IsEnabled = true);

public sealed record CaCertificateConfig(
    Guid Id,
    string DisplayName,
    CaCertificateSourceType SourceType,
    string FilePath,
    string PemContent,
    bool IsEnabled = true);

public sealed class LoadedClientCertificateBundle
{
    public required X509Certificate2 LeafCertificate { get; init; }

    public required IReadOnlyList<X509Certificate2> ChainCertificates { get; init; }

    public required IReadOnlyList<string> AcceptableIssuerNames { get; init; }
}

public sealed class LoadedTlsCertificates : IDisposable
{
    readonly List<X509Certificate2> _ownedCertificates = [];

    public X509Certificate2Collection AllClientCertificates { get; } = [];

    public List<LoadedClientCertificateBundle> ClientBundles { get; } = [];

    public X509Certificate2Collection TrustedCaCertificates { get; } = [];

    public void TrackOwned(X509Certificate2 certificate)
    {
        _ownedCertificates.Add(certificate);
    }

    public void Dispose()
    {
        foreach (var cert in _ownedCertificates)
        {
            try
            {
                cert.Dispose();
            }
            catch
            {
                // Ignore disposal errors during cleanup.
            }
        }

        _ownedCertificates.Clear();
    }
}

public sealed record OsStoreCertificateSummary(
    StoreLocation StoreLocation,
    string Thumbprint,
    string Sha256Fingerprint,
    string Subject,
    string Issuer,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    bool HasPrivateKey)
{
    public bool IsExpired => DateTimeOffset.UtcNow > NotAfter;

    public string DisplayLabel =>
        $"{ExtractCommonName(Subject)} — expires {NotAfter:yyyy-MM-dd} ({Thumbprint[..Math.Min(12, Thumbprint.Length)]}…)";

    internal static string ExtractCommonName(string distinguishedName)
    {
        if (string.IsNullOrWhiteSpace(distinguishedName))
        {
            return "(unnamed)";
        }

        foreach (var part in distinguishedName.Split(',', StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                return part[3..].Trim();
            }
        }

        return distinguishedName;
    }
}
