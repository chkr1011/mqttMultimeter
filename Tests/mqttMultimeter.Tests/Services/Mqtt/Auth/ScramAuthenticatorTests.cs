using System;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt.Auth;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Services.Mqtt.Auth;

[TestClass]
public sealed class ScramAuthenticatorTests
{
    [TestMethod]
    public void ScramSha256_Rfc7677Section3Vector_ComputesExactProofAndVerifiesServerSignature()
    {
        // Official RFC 7677 Section 3 test vector.
        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA256,
            userName: "user",
            password: "pencil",
            nonceGenerator: () => "rOprNGfwEbeRWgbNEkqO");

        var clientFirst = Encoding.UTF8.GetString(auth.CreateInitialData());
        Assert.AreEqual("n,,n=user,r=rOprNGfwEbeRWgbNEkqO", clientFirst);

        const string serverFirst = "r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096";
        var step = auth.ProcessServerChallenge(
            Encoding.UTF8.GetBytes(serverFirst),
            MqttAuthenticateReasonCode.ContinueAuthentication,
            reasonString: null);

        Assert.IsTrue(step.ShouldSendResponse);
        Assert.IsFalse(step.IsComplete);
        Assert.AreEqual(
            "c=biws,r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,p=dHzbZapWIk4jUhN+Ute9ytag9zjfMHgsqmmiz7AndVQ=",
            Encoding.UTF8.GetString(step.ResponseData!));

        const string serverFinal = "v=6rriTRBi23WpRR/wtup+mMhUZUn/dB5nLTJRsjl95G4=";
        var connAck = new MqttClientConnectResult
        {
            ResultCode = MqttClientConnectResultCode.Success,
            AuthenticationMethod = "SCRAM-SHA-256",
            AuthenticationData = Encoding.UTF8.GetBytes(serverFinal)
        };

        auth.VerifyConnectResult(connAck);
        Assert.IsTrue(auth.IsServerSignatureVerified);
    }

    [TestMethod]
    public void ScramSha1_Rfc5802Section5Vector_ComputesExactProofAndVerifiesServerSignature()
    {
        // Official RFC 5802 Section 5 test vector.
        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA1,
            userName: "user",
            password: "pencil",
            nonceGenerator: () => "fyko+d2lbbFgONRv9qkxdawL");

        var clientFirst = Encoding.UTF8.GetString(auth.CreateInitialData());
        Assert.AreEqual("n,,n=user,r=fyko+d2lbbFgONRv9qkxdawL", clientFirst);

        const string serverFirst = "r=fyko+d2lbbFgONRv9qkxdawL3rfcNHYJY1ZVvWVs7j,s=QSXCR+Q6sek8bf92,i=4096";
        var step = auth.ProcessServerChallenge(
            Encoding.UTF8.GetBytes(serverFirst),
            MqttAuthenticateReasonCode.ContinueAuthentication,
            reasonString: null);

        Assert.AreEqual(
            "c=biws,r=fyko+d2lbbFgONRv9qkxdawL3rfcNHYJY1ZVvWVs7j,p=v0X8v3Bz2T0CJGbJQyF0X+HI4Ts=",
            Encoding.UTF8.GetString(step.ResponseData!));

        const string serverFinal = "v=rmF9pqV8S7suAoZWja4dJRkFsKQ=";
        var finalStep = auth.ProcessServerChallenge(
            Encoding.UTF8.GetBytes(serverFinal),
            MqttAuthenticateReasonCode.Success,
            reasonString: null);

        Assert.IsFalse(finalStep.ShouldSendResponse);
        Assert.IsTrue(finalStep.IsComplete);
        Assert.IsTrue(auth.IsServerSignatureVerified);
    }

    [TestMethod]
    public void ScramSha512_FullExchangeWithAuthorizationId_VerifiesMutualSignature()
    {
        const string clientNonce = "testClientNonce123";
        const string combinedNonce = "testClientNonce123ServerPart456";
        var salt = Encoding.UTF8.GetBytes("0123456789abcdef");
        const int iterations = 2048;

        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA512,
            userName: "alice=1,2",
            password: "secret-password",
            authorizationId: "admin=root,ops",
            nonceGenerator: () => clientNonce);

        var clientFirst = Encoding.UTF8.GetString(auth.CreateInitialData());
        Assert.AreEqual("n,a=admin=3Droot=2Cops,n=alice=3D1=2C2,r=testClientNonce123", clientFirst);

        var serverFirst = $"r={combinedNonce},s={Convert.ToBase64String(salt)},i={iterations}";
        var step = auth.ProcessServerChallenge(
            Encoding.UTF8.GetBytes(serverFirst),
            MqttAuthenticateReasonCode.ContinueAuthentication,
            reasonString: null);

        var clientFinal = Encoding.UTF8.GetString(step.ResponseData!);
        var clientFinalWithoutProof = clientFinal[..clientFinal.IndexOf(",p=", StringComparison.Ordinal)];
        var authMessage = $"n=alice=3D1=2C2,r={clientNonce},{serverFirst},{clientFinalWithoutProof}";

        var saltedPassword = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes("secret-password"),
            salt,
            iterations,
            HashAlgorithmName.SHA512,
            64);
        var serverKey = HMACSHA512.HashData(saltedPassword, "Server Key"u8);
        var expectedServerSig = Convert.ToBase64String(HMACSHA512.HashData(serverKey, Encoding.UTF8.GetBytes(authMessage)));

        var connAck = new MqttClientConnectResult
        {
            ResultCode = MqttClientConnectResultCode.Success,
            AuthenticationMethod = "SCRAM-SHA-512",
            AuthenticationData = Encoding.UTF8.GetBytes($"v={expectedServerSig}")
        };

        auth.VerifyConnectResult(connAck);
        Assert.IsTrue(auth.IsServerSignatureVerified);
    }

    [TestMethod]
    public void ScramSha256_TamperedServerSignature_ThrowsAuthenticationException()
    {
        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA256,
            userName: "user",
            password: "pencil",
            nonceGenerator: () => "rOprNGfwEbeRWgbNEkqO");

        _ = auth.CreateInitialData();
        const string serverFirst = "r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096";
        _ = auth.ProcessServerChallenge(Encoding.UTF8.GetBytes(serverFirst), MqttAuthenticateReasonCode.ContinueAuthentication, null);

        var tamperedConnAck = new MqttClientConnectResult
        {
            ResultCode = MqttClientConnectResultCode.Success,
            AuthenticationData = Encoding.UTF8.GetBytes("v=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")
        };

        Assert.ThrowsExactly<AuthenticationException>(() => auth.VerifyConnectResult(tamperedConnAck));
    }

    [TestMethod]
    public void ScramSha256_ServerNonceNotExtendingClientNonce_ThrowsAuthenticationException()
    {
        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA256,
            userName: "user",
            password: "pencil",
            nonceGenerator: () => "expectedClientNonce");

        _ = auth.CreateInitialData();

        const string invalidServerFirst = "r=completelyDifferentNonce,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096";
        Assert.ThrowsExactly<AuthenticationException>(() =>
            auth.ProcessServerChallenge(Encoding.UTF8.GetBytes(invalidServerFirst), MqttAuthenticateReasonCode.ContinueAuthentication, null));
    }

    [TestMethod]
    public void ScramSha256_ServerErrorAttribute_ThrowsAuthenticationExceptionWithServerReason()
    {
        using var auth = new ScramAuthenticator(
            HashAlgorithmName.SHA256,
            userName: "user",
            password: "pencil",
            nonceGenerator: () => "rOprNGfwEbeRWgbNEkqO");

        _ = auth.CreateInitialData();
        const string serverFirst = "r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096";
        _ = auth.ProcessServerChallenge(Encoding.UTF8.GetBytes(serverFirst), MqttAuthenticateReasonCode.ContinueAuthentication, null);

        var ex = Assert.ThrowsExactly<AuthenticationException>(() =>
            auth.ProcessServerChallenge(Encoding.UTF8.GetBytes("e=invalid-proof"), MqttAuthenticateReasonCode.ContinueAuthentication, null));

        Assert.Contains("invalid-proof", ex.Message);
    }
}
