using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt.Tls;
using mqttMultimeter.Tests.TestInfrastructure;

namespace mqttMultimeter.Tests.Services.Mqtt.Tls;

[TestClass]
public sealed class CertificateAndTlsTests
{
    [TestMethod]
    public void CertificateBundleLoader_LoadsMultipleClientCertificatesAndFullChainsAndSelectsMatchingIssuer()
    {
        using var tempDir = new TemporaryDirectory();

        // Create two distinct PKIs (Root A -> Intermediate A -> Client A, and Root B -> Client B).
        using var rootA = CreateCaCertificate("CN=Test Root CA A");
        using var intermediateA = CreateIntermediateCaCertificate("CN=Test Intermediate CA A", rootA);
        using var clientA = CreateLeafCertificate("CN=client-a", intermediateA, isServer: false);

        using var rootB = CreateCaCertificate("CN=Test Root CA B");
        using var clientB = CreateLeafCertificate("CN=client-b", rootB, isServer: false);

        // Bundle A: PEM full chain (leaf + intermediate) + encrypted private key file!
        var certAPemPath = Path.Combine(tempDir.Path, "client-a-chain.pem");
        var keyAPemPath = Path.Combine(tempDir.Path, "client-a.key");
        File.WriteAllText(certAPemPath, clientA.ExportCertificatePem() + "\n" + intermediateA.ExportCertificatePem());
        using (var rsaA = clientA.GetRSAPrivateKey()!)
        {
            var encryptedKeyPem = rsaA.ExportEncryptedPkcs8PrivateKeyPem(
                "passphrase-A",
                new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 10_000));
            File.WriteAllText(keyAPemPath, encryptedKeyPem);
        }

        // Bundle B: PKCS#12 (.pfx) containing leaf + root cert!
        var pfxBPath = Path.Combine(tempDir.Path, "client-b.pfx");
        var pfxCollection = new X509Certificate2Collection { clientB, rootB };
        File.WriteAllBytes(pfxBPath, pfxCollection.Export(X509ContentType.Pkcs12, "pfx-secret-B")!);

        var configs = new[]
        {
            new ClientCertificateConfig(
                Guid.NewGuid(), "Client A (PEM Chain)", ClientCertificateSourceType.PemFile,
                certAPemPath, keyAPemPath, string.Empty, string.Empty, string.Empty, "passphrase-A",
                StoreLocation.CurrentUser, string.Empty),
            new ClientCertificateConfig(
                Guid.NewGuid(), "Client B (PKCS12)", ClientCertificateSourceType.Pkcs12File,
                pfxBPath, string.Empty, string.Empty, string.Empty, string.Empty, "pfx-secret-B",
                StoreLocation.CurrentUser, string.Empty)
        };

        using var loaded = CertificateBundleLoader.Load(configs, []);

        Assert.HasCount(2, loaded.ClientBundles);
        Assert.IsTrue(loaded.ClientBundles[0].LeafCertificate.HasPrivateKey);
        Assert.HasCount(1, loaded.ClientBundles[0].ChainCertificates); // Intermediate A preserved!
        Assert.IsTrue(loaded.ClientBundles[1].LeafCertificate.HasPrivateKey);
        Assert.HasCount(1, loaded.ClientBundles[1].ChainCertificates); // Root B preserved!
        Assert.HasCount(4, loaded.AllClientCertificates); // 2 leaves + 2 chain certs!

        // Broker accepts Root B -> selector picks Client B.
        var pickedB = CertificateBundleLoader.SelectClientCertificate(loaded, [rootB.Subject], loaded.AllClientCertificates);
        Assert.AreEqual(clientB.Thumbprint, ((X509Certificate2)pickedB!).Thumbprint);

        // Broker accepts Root A (via intermediate chain of Client A!) -> selector picks Client A.
        var pickedA = CertificateBundleLoader.SelectClientCertificate(loaded, [rootA.Subject], loaded.AllClientCertificates);
        Assert.AreEqual(clientA.Thumbprint, ((X509Certificate2)pickedA!).Thumbprint);

        // No acceptable issuers -> falls back to first configured client cert (Client A).
        var fallback = CertificateBundleLoader.SelectClientCertificate(loaded, [], loaded.AllClientCertificates);
        Assert.AreEqual(clientA.Thumbprint, ((X509Certificate2)fallback!).Thumbprint);
    }

    [TestMethod]
    public void CertificateBundleLoader_InlinePemChainWithIntermediateAndPrivateKey_LoadsCorrectLeaf()
    {
        using var root = CreateCaCertificate("CN=Inline Root CA");
        using var intermediate = CreateIntermediateCaCertificate("CN=Inline Intermediate CA", root);
        using var client = CreateLeafCertificate("CN=inline-client", intermediate, isServer: false);

        // Intentionally place intermediate BEFORE leaf in inline PEM to verify key-to-leaf matching!
        var inlineCertChain = intermediate.ExportCertificatePem() + "\n" + client.ExportCertificatePem();
        var inlineKey = client.GetRSAPrivateKey()!.ExportPkcs8PrivateKeyPem();

        var config = new ClientCertificateConfig(
            Guid.NewGuid(), "Inline PEM", ClientCertificateSourceType.PemInline,
            string.Empty, string.Empty, string.Empty, inlineCertChain, inlineKey, string.Empty,
            StoreLocation.CurrentUser, string.Empty);

        using var loaded = CertificateBundleLoader.Load([config], []);

        Assert.HasCount(1, loaded.ClientBundles);
        Assert.AreEqual(client.Thumbprint, loaded.ClientBundles[0].LeafCertificate.Thumbprint);
        Assert.IsTrue(loaded.ClientBundles[0].LeafCertificate.HasPrivateKey);
        Assert.HasCount(1, loaded.ClientBundles[0].ChainCertificates);
        Assert.AreEqual(intermediate.Thumbprint, loaded.ClientBundles[0].ChainCertificates[0].Thumbprint);
    }

    [TestMethod]
    public void TlsCertificateValidator_CustomCaChainAndFingerprintPinning_ValidateAccurately()
    {
        using var root = CreateCaCertificate("CN=Private MQTT Root CA");
        using var intermediate = CreateIntermediateCaCertificate("CN=Private MQTT Intermediate CA", root);
        using var serverCert = CreateLeafCertificate("CN=broker.internal.test", intermediate, isServer: true, dnsSan: "*.internal.test");

        var caCollection = new X509Certificate2Collection { root, intermediate };

        // Custom CA chain + wildcard SAN match -> valid!
        var validResult = TlsCertificateValidator.Validate(
            serverCert,
            serverChain: null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            expectedTargetHost: "mqtt.internal.test",
            ignoreCertificateErrors: false,
            customTrustChain: caCollection,
            pinnedSha256Fingerprint: null);
        Assert.IsTrue(validResult.IsValid, string.Join("; ", validResult.Errors));
        Assert.IsTrue(validResult.UsedCustomTrustChain);

        // Custom CA chain + wrong hostname -> rejected!
        var wrongHostResult = TlsCertificateValidator.Validate(
            serverCert,
            serverChain: null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            expectedTargetHost: "wrong.other.test",
            ignoreCertificateErrors: false,
            customTrustChain: caCollection,
            pinnedSha256Fingerprint: null);
        Assert.IsFalse(wrongHostResult.IsValid);
        Assert.IsTrue(wrongHostResult.Errors.Any(e => e.Contains("Hostname mismatch", StringComparison.OrdinalIgnoreCase)));

        // SHA-256 fingerprint pin match -> trusted even without custom CA!
        var sha256 = TlsCertificateValidator.ComputeSha256Fingerprint(serverCert);
        var pinMatch = TlsCertificateValidator.Validate(
            serverCert,
            serverChain: null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            expectedTargetHost: "anything",
            ignoreCertificateErrors: false,
            customTrustChain: null,
            pinnedSha256Fingerprint: sha256);
        Assert.IsTrue(pinMatch.IsValid);
        Assert.IsTrue(pinMatch.MatchedPinnedFingerprint);

        // SHA-256 fingerprint pin mismatch -> rejected!
        var pinMismatch = TlsCertificateValidator.Validate(
            serverCert,
            serverChain: null,
            SslPolicyErrors.None,
            expectedTargetHost: "mqtt.internal.test",
            ignoreCertificateErrors: false,
            customTrustChain: null,
            pinnedSha256Fingerprint: new string('A', 64));
        Assert.IsFalse(pinMismatch.IsValid);
        Assert.IsTrue(pinMismatch.Errors.Any(e => e.Contains("does not match pinned fingerprint", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task TlsBrokerInspectorService_LoopbackTlsServer_InspectsChainProtocolAndPinning()
    {
        using var root = CreateCaCertificate("CN=Loopback Root CA");
        using var serverCert = CreateLeafCertificate("CN=localhost", root, isServer: true, dnsSan: "localhost");
        var expectedPin = TlsCertificateValidator.ComputeSha256Fingerprint(serverCert);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var serverCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(async () =>
        {
            var drainBuffer = new byte[1];
            for (var i = 0; i < 2; i++)
            {
                using var client = await listener.AcceptTcpClientAsync(serverCts.Token);
                await using var ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = serverCert,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    ClientCertificateRequired = false
                }, serverCts.Token);

                // Wait for the client to finish inspecting and close the connection to avoid TLS 1.3 EOF races.
                try
                {
                    _ = await ssl.ReadAsync(drainBuffer, serverCts.Token);
                }
                catch (IOException)
                {
                }
            }
        }, serverCts.Token);

        var inspector = new TlsBrokerInspectorService();

        // 1. Without custom CA or pin -> handshake inspects cert chain, validation fails with untrusted root.
        var untrustedReport = await inspector.InspectAsync(new TlsInspectionRequest(
            Host: "127.0.0.1",
            Port: port,
            TlsVersion: SslProtocols.Tls12 | SslProtocols.Tls13,
            SniTargetHost: "localhost",
            AlpnProtocols: [],
            IgnoreCertificateErrors: false,
            PinnedSha256Fingerprint: null,
            ClientCertificates: [],
            CaCertificates: [],
            Timeout: TimeSpan.FromSeconds(5)));

        Assert.IsTrue(untrustedReport.HandshakeSucceeded, untrustedReport.HandshakeError);
        Assert.IsFalse(untrustedReport.ValidationPassed);
        Assert.AreEqual(expectedPin, untrustedReport.LeafSha256Fingerprint);
        Assert.IsNotEmpty(untrustedReport.CertificateChain);
        Assert.AreEqual("localhost", untrustedReport.EffectiveTargetHost);

        // 2. With custom CA inline PEM -> validation passes!
        var trustedReport = await inspector.InspectAsync(new TlsInspectionRequest(
            Host: "127.0.0.1",
            Port: port,
            TlsVersion: SslProtocols.Tls12 | SslProtocols.Tls13,
            SniTargetHost: "localhost",
            AlpnProtocols: [],
            IgnoreCertificateErrors: false,
            PinnedSha256Fingerprint: null,
            ClientCertificates: [],
            CaCertificates:
            [
                new CaCertificateConfig(Guid.NewGuid(), "Loopback CA", CaCertificateSourceType.InlinePem, string.Empty, root.ExportCertificatePem())
            ],
            Timeout: TimeSpan.FromSeconds(5)));

        Assert.IsTrue(trustedReport.HandshakeSucceeded, trustedReport.HandshakeError);
        Assert.IsTrue(trustedReport.ValidationPassed, string.Join("; ", trustedReport.ValidationErrors));
        Assert.IsTrue(trustedReport.UsedCustomTrustChain);

        await serverTask;
    }

    static X509Certificate2 CreateCaCertificate(string subjectName)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subjectName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, critical: false));
        var now = DateTimeOffset.UtcNow;
        return req.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));
    }

    static X509Certificate2 CreateIntermediateCaCertificate(string subjectName, X509Certificate2 issuer)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subjectName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, critical: false));
        var now = DateTimeOffset.UtcNow;
        var serial = RandomNumberGenerator.GetBytes(12);
        using var signed = req.Create(issuer, now.AddDays(-1), now.AddDays(25), serial);
        return signed.CopyWithPrivateKey(rsa);
    }

    static X509Certificate2 CreateLeafCertificate(string subjectName, X509Certificate2 issuer, bool isServer, string? dnsSan = null)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subjectName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new Oid(isServer ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2")],
            critical: false));

        if (!string.IsNullOrWhiteSpace(dnsSan))
        {
            var sanBuilder = new SubjectAlternativeNameBuilder();
            sanBuilder.AddDnsName(dnsSan);
            req.CertificateExtensions.Add(sanBuilder.Build());
        }

        var now = DateTimeOffset.UtcNow;
        var serial = RandomNumberGenerator.GetBytes(12);
        using var signed = req.Create(issuer, now.AddDays(-1), now.AddDays(20), serial);
        if (!OperatingSystem.IsWindows())
        {
            return signed.CopyWithPrivateKey(rsa);
        }

        // Windows SChannel requires a persisted CNG key rather than an ephemeral CopyWithPrivateKey instance.
        using var ephemeral = signed.CopyWithPrivateKey(rsa);
        var pkcs12 = ephemeral.Export(X509ContentType.Pkcs12);
        return X509CertificateLoader.LoadPkcs12(
            pkcs12,
            password: null,
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }
}
