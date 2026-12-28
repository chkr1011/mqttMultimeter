using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace mqttMultimeter.Services.Mqtt.Tls;

/// <summary>
/// Loads multiple client certificates, full certificate chains (PEM / PKCS#12 / OS Certificate Store),
/// and custom CA trust chains, and selects the best client certificate for a broker's acceptable issuers.
/// </summary>
public static class CertificateBundleLoader
{
    public static LoadedTlsCertificates Load(
        IEnumerable<ClientCertificateConfig> clientConfigs,
        IEnumerable<CaCertificateConfig> caConfigs)
    {
        ArgumentNullException.ThrowIfNull(clientConfigs);
        ArgumentNullException.ThrowIfNull(caConfigs);

        var loaded = new LoadedTlsCertificates();
        var seenClientThumbprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenCaThumbprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var config in clientConfigs)
            {
                if (!config.IsEnabled)
                {
                    continue;
                }

                var bundle = LoadClientBundle(config, loaded);
                if (bundle is null)
                {
                    continue;
                }

                loaded.ClientBundles.Add(bundle);

                if (seenClientThumbprints.Add(bundle.LeafCertificate.Thumbprint))
                {
                    loaded.AllClientCertificates.Add(bundle.LeafCertificate);
                }

                foreach (var chainCert in bundle.ChainCertificates)
                {
                    if (seenClientThumbprints.Add(chainCert.Thumbprint))
                    {
                        loaded.AllClientCertificates.Add(chainCert);
                    }
                }
            }

            foreach (var caConfig in caConfigs)
            {
                if (!caConfig.IsEnabled)
                {
                    continue;
                }

                foreach (var caCert in LoadCaCertificates(caConfig))
                {
                    loaded.TrackOwned(caCert);
                    if (seenCaThumbprints.Add(caCert.Thumbprint))
                    {
                        loaded.TrustedCaCertificates.Add(caCert);
                    }
                }
            }

            return loaded;
        }
        catch
        {
            loaded.Dispose();
            throw;
        }
    }

    public static X509Certificate? SelectClientCertificate(
        LoadedTlsCertificates loaded,
        string[]? acceptableIssuers,
        X509CertificateCollection? localCertificates)
    {
        ArgumentNullException.ThrowIfNull(loaded);

        if (loaded.ClientBundles.Count == 0)
        {
            return localCertificates is { Count: > 0 } ? localCertificates[0] : null;
        }

        if (acceptableIssuers is { Length: > 0 })
        {
            var normalizedAccepted = acceptableIssuers
                .Where(static i => !string.IsNullOrWhiteSpace(i))
                .Select(NormalizeDistinguishedName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (normalizedAccepted.Count > 0)
            {
                foreach (var bundle in loaded.ClientBundles)
                {
                    if (bundle.AcceptableIssuerNames.Any(issuer => normalizedAccepted.Contains(issuer)))
                    {
                        return bundle.LeafCertificate;
                    }
                }
            }
        }

        return loaded.ClientBundles[0].LeafCertificate;
    }

    public static IReadOnlyList<OsStoreCertificateSummary> ListOsStoreCertificates(StoreLocation location)
    {
        var results = new List<OsStoreCertificateSummary>();

        try
        {
            using var store = new X509Store(StoreName.My, location);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);

            foreach (var cert in store.Certificates)
            {
                if (!cert.HasPrivateKey)
                {
                    continue;
                }

                results.Add(new OsStoreCertificateSummary(
                    StoreLocation: location,
                    Thumbprint: cert.Thumbprint,
                    Sha256Fingerprint: TlsCertificateValidator.ComputeSha256Fingerprint(cert),
                    Subject: cert.Subject,
                    Issuer: cert.Issuer,
                    NotBefore: new DateTimeOffset(cert.NotBefore.ToUniversalTime(), TimeSpan.Zero),
                    NotAfter: new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero),
                    HasPrivateKey: cert.HasPrivateKey));
            }
        }
        catch (CryptographicException)
        {
            // Store does not exist or is inaccessible on this platform/user account.
        }
        catch (PlatformNotSupportedException)
        {
            // Not supported on this OS.
        }

        return results
            .OrderBy(static c => c.IsExpired)
            .ThenByDescending(static c => c.NotAfter)
            .ToList();
    }

    static LoadedClientCertificateBundle? LoadClientBundle(ClientCertificateConfig config, LoadedTlsCertificates tracker)
    {
        return config.SourceType switch
        {
            ClientCertificateSourceType.Pkcs12File => LoadPkcs12Bundle(config, tracker),
            ClientCertificateSourceType.PemFile => LoadPemFileBundle(config, tracker),
            ClientCertificateSourceType.PemInline => LoadPemInlineBundle(config, tracker),
            ClientCertificateSourceType.OsCertificateStore => LoadOsStoreBundle(config, tracker),
            _ => throw new NotSupportedException($"Unsupported client certificate source '{config.SourceType}'.")
        };
    }

    static LoadedClientCertificateBundle? LoadPkcs12Bundle(ClientCertificateConfig config, LoadedTlsCertificates tracker)
    {
        if (string.IsNullOrWhiteSpace(config.CertificatePath))
        {
            return null;
        }

        var path = config.CertificatePath.Trim();
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Client certificate file not found: '{path}'.", path);
        }

        var ext = Path.GetExtension(path);
        var isPemExtension = ext.Equals(".pem", StringComparison.OrdinalIgnoreCase) ||
                             ext.Equals(".crt", StringComparison.OrdinalIgnoreCase) ||
                             ext.Equals(".cer", StringComparison.OrdinalIgnoreCase);

        // Maintain seamless backward compatibility if a user points a PEM file in PKCS#12 mode.
        if (isPemExtension && FileContainsPemMarkers(path))
        {
            return LoadPemFileBundle(config, tracker);
        }

        var keyFlags = GetKeyStorageFlags();
        var collection = X509CertificateLoader.LoadPkcs12CollectionFromFile(
            path,
            string.IsNullOrEmpty(config.Password) ? null : config.Password,
            keyFlags);

        X509Certificate2? leaf = null;
        var chainCerts = new List<X509Certificate2>();

        foreach (var cert in collection)
        {
            tracker.TrackOwned(cert);
            if (leaf is null && cert.HasPrivateKey)
            {
                leaf = cert;
            }
            else
            {
                chainCerts.Add(cert);
            }
        }

        if (leaf is null && chainCerts.Count > 0)
        {
            leaf = chainCerts[0];
            chainCerts.RemoveAt(0);
        }

        if (leaf is null)
        {
            throw new CryptographicException($"No certificates were found in PKCS#12 file '{path}'.");
        }

        AppendExtraChainFile(config.ChainPath, leaf, chainCerts, tracker);

        return CreateBundle(leaf, chainCerts);
    }

    static LoadedClientCertificateBundle? LoadPemFileBundle(ClientCertificateConfig config, LoadedTlsCertificates tracker)
    {
        if (string.IsNullOrWhiteSpace(config.CertificatePath))
        {
            return null;
        }

        var certPath = config.CertificatePath.Trim();
        if (!File.Exists(certPath))
        {
            throw new FileNotFoundException($"Client certificate PEM file not found: '{certPath}'.", certPath);
        }

        var certPem = File.ReadAllText(certPath);
        var keyPem = string.Empty;

        if (!string.IsNullOrWhiteSpace(config.PrivateKeyPath))
        {
            var keyPath = config.PrivateKeyPath.Trim();
            if (!File.Exists(keyPath))
            {
                throw new FileNotFoundException($"Client private key file not found: '{keyPath}'.", keyPath);
            }

            keyPem = File.ReadAllText(keyPath);
        }
        else if (ContainsPrivateKeyPem(certPem))
        {
            // Combined PEM file containing both certificate(s) and private key.
            keyPem = certPem;
        }

        var extraChainPem = string.Empty;
        if (!string.IsNullOrWhiteSpace(config.ChainPath))
        {
            var chainPath = config.ChainPath.Trim();
            if (!File.Exists(chainPath))
            {
                throw new FileNotFoundException($"Client certificate chain file not found: '{chainPath}'.", chainPath);
            }

            extraChainPem = File.ReadAllText(chainPath);
        }

        return LoadFromPemStrings(certPem, keyPem, extraChainPem, config.Password, tracker);
    }

    static LoadedClientCertificateBundle? LoadPemInlineBundle(ClientCertificateConfig config, LoadedTlsCertificates tracker)
    {
        if (string.IsNullOrWhiteSpace(config.CertificatePem))
        {
            return null;
        }

        var certPem = config.CertificatePem;
        var keyPem = !string.IsNullOrWhiteSpace(config.PrivateKeyPem)
            ? config.PrivateKeyPem
            : ContainsPrivateKeyPem(certPem) ? certPem : string.Empty;

        return LoadFromPemStrings(certPem, keyPem, extraChainPem: string.Empty, config.Password, tracker);
    }

    internal static LoadedClientCertificateBundle LoadFromPemStrings(
        string certPem,
        string keyPem,
        string extraChainPem,
        string? passphrase,
        LoadedTlsCertificates tracker)
    {
        var parsedChain = new X509Certificate2Collection();
        parsedChain.ImportFromPem(certPem);

        if (parsedChain.Count == 0)
        {
            throw new CryptographicException("No X.509 certificates found in the provided PEM content.");
        }

        X509Certificate2? leafWithKey = null;
        var chainCerts = new List<X509Certificate2>();

        if (!string.IsNullOrWhiteSpace(keyPem))
        {
            var certBlocks = ExtractPemCertificateBlocks(certPem);
            Exception? lastKeyError = null;

            foreach (var certBlock in certBlocks)
            {
                try
                {
                    var candidate = string.IsNullOrEmpty(passphrase)
                        ? X509Certificate2.CreateFromPem(certBlock, keyPem)
                        : X509Certificate2.CreateFromEncryptedPem(certBlock, keyPem, passphrase);

                    candidate = NormalizeForWindowsSChannel(candidate);
                    leafWithKey = candidate;
                    tracker.TrackOwned(leafWithKey);
                    break;
                }
                catch (CryptographicException ex)
                {
                    lastKeyError = ex;
                }
            }

            if (leafWithKey is null)
            {
                throw new CryptographicException(
                    $"Failed to pair the client certificate with the provided private key: {lastKeyError?.Message ?? "Key does not match any certificate in the PEM chain."}",
                    lastKeyError);
            }

            foreach (var cert in parsedChain)
            {
                if (string.Equals(cert.Thumbprint, leafWithKey.Thumbprint, StringComparison.OrdinalIgnoreCase))
                {
                    cert.Dispose();
                    continue;
                }

                tracker.TrackOwned(cert);
                chainCerts.Add(cert);
            }
        }
        else
        {
            // No private key provided (e.g. certificate-only fallback).
            leafWithKey = parsedChain[0];
            tracker.TrackOwned(leafWithKey);

            for (var i = 1; i < parsedChain.Count; i++)
            {
                tracker.TrackOwned(parsedChain[i]);
                chainCerts.Add(parsedChain[i]);
            }
        }

        if (!string.IsNullOrWhiteSpace(extraChainPem))
        {
            var extraChain = new X509Certificate2Collection();
            extraChain.ImportFromPem(extraChainPem);
            foreach (var extra in extraChain)
            {
                if (string.Equals(extra.Thumbprint, leafWithKey.Thumbprint, StringComparison.OrdinalIgnoreCase) ||
                    chainCerts.Any(c => string.Equals(c.Thumbprint, extra.Thumbprint, StringComparison.OrdinalIgnoreCase)))
                {
                    extra.Dispose();
                    continue;
                }

                tracker.TrackOwned(extra);
                chainCerts.Add(extra);
            }
        }

        return CreateBundle(leafWithKey, chainCerts);
    }

    static LoadedClientCertificateBundle? LoadOsStoreBundle(ClientCertificateConfig config, LoadedTlsCertificates tracker)
    {
        if (string.IsNullOrWhiteSpace(config.StoreThumbprint))
        {
            return null;
        }

        var targetThumbprint = TlsCertificateValidator.NormalizeFingerprint(config.StoreThumbprint);
        using var store = new X509Store(StoreName.My, config.StoreLocation);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);

        X509Certificate2? matched = null;
        foreach (var cert in store.Certificates)
        {
            var sha1 = TlsCertificateValidator.NormalizeFingerprint(cert.Thumbprint);
            var sha256 = TlsCertificateValidator.NormalizeFingerprint(TlsCertificateValidator.ComputeSha256Fingerprint(cert));

            if (string.Equals(sha1, targetThumbprint, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sha256, targetThumbprint, StringComparison.OrdinalIgnoreCase))
            {
                matched = cert;
                break;
            }
        }

        if (matched is null)
        {
            throw new CryptographicException(
                $"Client certificate with thumbprint '{config.StoreThumbprint}' was not found in OS store '{config.StoreLocation}\\My'.");
        }

        tracker.TrackOwned(matched);

        var chainCerts = new List<X509Certificate2>();
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        if (chain.Build(matched))
        {
            for (var i = 1; i < chain.ChainElements.Count; i++)
            {
                var elementCert = X509CertificateLoader.LoadCertificate(chain.ChainElements[i].Certificate.RawData);
                tracker.TrackOwned(elementCert);
                chainCerts.Add(elementCert);
            }
        }

        AppendExtraChainFile(config.ChainPath, matched, chainCerts, tracker);

        return CreateBundle(matched, chainCerts);
    }

    static IEnumerable<X509Certificate2> LoadCaCertificates(CaCertificateConfig config)
    {
        if (config.SourceType == CaCertificateSourceType.InlinePem)
        {
            if (string.IsNullOrWhiteSpace(config.PemContent))
            {
                return [];
            }

            var collection = new X509Certificate2Collection();
            collection.ImportFromPem(config.PemContent);
            if (collection.Count == 0)
            {
                throw new CryptographicException("No CA certificates were found in the inline PEM text.");
            }

            return collection.Cast<X509Certificate2>().ToList();
        }

        if (string.IsNullOrWhiteSpace(config.FilePath))
        {
            return [];
        }

        var path = config.FilePath.Trim();
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"CA certificate file not found: '{path}'.", path);
        }

        if (FileContainsPemMarkers(path))
        {
            var collection = new X509Certificate2Collection();
            collection.ImportFromPemFile(path);
            if (collection.Count == 0)
            {
                throw new CryptographicException($"No CA certificates were found in PEM file '{path}'.");
            }

            return collection.Cast<X509Certificate2>().ToList();
        }

        return [X509CertificateLoader.LoadCertificateFromFile(path)];
    }

    static void AppendExtraChainFile(
        string? chainPath,
        X509Certificate2 leaf,
        List<X509Certificate2> chainCerts,
        LoadedTlsCertificates tracker)
    {
        if (string.IsNullOrWhiteSpace(chainPath))
        {
            return;
        }

        var trimmed = chainPath.Trim();
        if (!File.Exists(trimmed))
        {
            throw new FileNotFoundException($"Certificate chain file not found: '{trimmed}'.", trimmed);
        }

        var extraChain = new X509Certificate2Collection();
        if (FileContainsPemMarkers(trimmed))
        {
            extraChain.ImportFromPemFile(trimmed);
        }
        else
        {
            extraChain.Add(X509CertificateLoader.LoadCertificateFromFile(trimmed));
        }

        foreach (var cert in extraChain)
        {
            if (string.Equals(cert.Thumbprint, leaf.Thumbprint, StringComparison.OrdinalIgnoreCase) ||
                chainCerts.Any(c => string.Equals(c.Thumbprint, cert.Thumbprint, StringComparison.OrdinalIgnoreCase)))
            {
                cert.Dispose();
                continue;
            }

            tracker.TrackOwned(cert);
            chainCerts.Add(cert);
        }
    }

    static LoadedClientCertificateBundle CreateBundle(X509Certificate2 leaf, List<X509Certificate2> chainCerts)
    {
        var issuers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NormalizeDistinguishedName(leaf.Issuer)
        };

        foreach (var chainCert in chainCerts)
        {
            issuers.Add(NormalizeDistinguishedName(chainCert.Subject));
            issuers.Add(NormalizeDistinguishedName(chainCert.Issuer));
        }

        return new LoadedClientCertificateBundle
        {
            LeafCertificate = leaf,
            ChainCertificates = chainCerts,
            AcceptableIssuerNames = issuers.ToList()
        };
    }

    static X509Certificate2 NormalizeForWindowsSChannel(X509Certificate2 cert)
    {
        if (!OperatingSystem.IsWindows() || !cert.HasPrivateKey)
        {
            return cert;
        }

        // On Windows, SChannel cannot access ephemeral CNG keys directly from CreateFromPem;
        // re-importing through an in-memory PKCS#12 blob makes the private key usable by SslStream.
        var pkcs12Bytes = cert.Export(X509ContentType.Pkcs12);
        try
        {
            var reimported = X509CertificateLoader.LoadPkcs12(
                pkcs12Bytes,
                password: null,
                X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
            cert.Dispose();
            return reimported;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs12Bytes);
        }
    }

    static X509KeyStorageFlags GetKeyStorageFlags() =>
        OperatingSystem.IsWindows()
            ? X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable
            : X509KeyStorageFlags.EphemeralKeySet;

    static bool FileContainsPemMarkers(string path)
    {
        var text = File.ReadAllText(path);
        return text.Contains("-----BEGIN ", StringComparison.Ordinal);
    }

    static bool ContainsPrivateKeyPem(string pem) =>
        pem.Contains("PRIVATE KEY-----", StringComparison.Ordinal);

    internal static IReadOnlyList<string> ExtractPemCertificateBlocks(string pem)
    {
        const string beginMarker = "-----BEGIN CERTIFICATE-----";
        const string endMarker = "-----END CERTIFICATE-----";

        var blocks = new List<string>();
        var searchStart = 0;

        while (searchStart < pem.Length)
        {
            var beginIndex = pem.IndexOf(beginMarker, searchStart, StringComparison.Ordinal);
            if (beginIndex < 0)
            {
                break;
            }

            var endIndex = pem.IndexOf(endMarker, beginIndex, StringComparison.Ordinal);
            if (endIndex < 0)
            {
                break;
            }

            var blockEnd = endIndex + endMarker.Length;
            blocks.Add(pem[beginIndex..blockEnd]);
            searchStart = blockEnd;
        }

        return blocks;
    }

    internal static string NormalizeDistinguishedName(string dn)
    {
        if (string.IsNullOrWhiteSpace(dn))
        {
            return string.Empty;
        }

        try
        {
            var parsed = new X500DistinguishedName(dn);
            return parsed.Decode(X500DistinguishedNameFlags.UseCommas | X500DistinguishedNameFlags.DoNotUseQuotes).Trim();
        }
        catch (CryptographicException)
        {
            return dn.Trim();
        }
    }
}
