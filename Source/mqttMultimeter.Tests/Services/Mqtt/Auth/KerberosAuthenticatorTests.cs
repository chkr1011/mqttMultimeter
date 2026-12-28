using System;
using System.Collections.Generic;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt.Auth;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Services.Mqtt.Auth;

[TestClass]
public sealed class KerberosAuthenticatorTests
{
    [TestMethod]
    public void Gs2Krb5_Mqtt5SpecSection412ServerInitiatedFlow_CompletesMultiStepExchange()
    {
        // Build a synthetic RFC 2743 GSS-API initial token: 0x60 <len> 0x06 <oidLen> <krb5-oid> <inner-ap-req>
        byte[] krb5Oid = [0x2A, 0x86, 0x48, 0x86, 0xF7, 0x12, 0x01, 0x02, 0x02];
        byte[] innerToken = [0x01, 0x00, 0xDE, 0xAD, 0xBE, 0xEF];
        var gssWrappedToken = BuildGssInitialToken(krb5Oid, innerToken);

        var fakeContext = new FakeNegotiateContext(
            steps:
            [
                (gssWrappedToken, NegotiateAuthenticationStatusCode.ContinueNeeded),
                (null, NegotiateAuthenticationStatusCode.Completed)
            ],
            mutuallyAuthenticated: true);

        var options = new KerberosAuthOptions(
            ServicePrincipalName: "mqtt/broker.example.test",
            AuthorizationId: "svc-reader",
            RequireMutualAuthentication: true,
            SendInitialTokenInConnect: false);

        using var auth = new KerberosGs2Authenticator(options, (_, _) => fakeContext);

        // Step 1: CONNECT carries Method="GS2-KRB5" and no initial data (MQTT 5.0 §4.12 example).
        Assert.AreEqual("GS2-KRB5", auth.MethodName);
        Assert.IsNull(auth.CreateInitialData());

        // Step 2: Broker sends AUTH(0x18) empty -> client replies with GS2 header + stripped inner Kerberos token.
        var step1 = auth.ProcessServerChallenge(ReadOnlySpan<byte>.Empty, MqttAuthenticateReasonCode.ContinueAuthentication, null);
        Assert.IsTrue(step1.ShouldSendResponse);
        Assert.IsFalse(step1.IsComplete);

        var expectedHeader = Encoding.UTF8.GetBytes("n,a=svc-reader,");
        var expectedPayload = new byte[expectedHeader.Length + innerToken.Length];
        Buffer.BlockCopy(expectedHeader, 0, expectedPayload, 0, expectedHeader.Length);
        Buffer.BlockCopy(innerToken, 0, expectedPayload, expectedHeader.Length, innerToken.Length);
        CollectionAssert.AreEqual(expectedPayload, step1.ResponseData);

        // Step 3: Broker sends AUTH(0x18) with AP-REP reply context token -> client verifies mutual auth and sends empty AUTH(0x18).
        var serverReplyToken = new byte[] { 0x02, 0x00, 0xCA, 0xFE };
        var step2 = auth.ProcessServerChallenge(serverReplyToken, MqttAuthenticateReasonCode.ContinueAuthentication, null);
        Assert.IsTrue(step2.ShouldSendResponse);
        Assert.IsTrue(step2.IsComplete);
        Assert.IsEmpty(step2.ResponseData!);
        CollectionAssert.AreEqual(serverReplyToken, fakeContext.ReceivedBlobs[1]);

        // Step 4: Broker sends CONNACK(Success).
        auth.VerifyConnectResult(new MqttClientConnectResult { ResultCode = MqttClientConnectResultCode.Success });
    }

    [TestMethod]
    public void Gs2Krb5_RequireMutualAuthNotSatisfied_ThrowsAuthenticationException()
    {
        var fakeContext = new FakeNegotiateContext(
            steps:
            [
                ([0x01, 0x00, 0xAA], NegotiateAuthenticationStatusCode.Completed)
            ],
            mutuallyAuthenticated: false);

        var options = new KerberosAuthOptions(
            ServicePrincipalName: "mqtt/broker.example.test",
            RequireMutualAuthentication: true,
            SendInitialTokenInConnect: true);

        using var auth = new KerberosGs2Authenticator(options, (_, _) => fakeContext);
        var initial = auth.CreateInitialData();
        Assert.IsNotNull(initial);

        Assert.ThrowsExactly<AuthenticationException>(() =>
            auth.VerifyConnectResult(new MqttClientConnectResult { ResultCode = MqttClientConnectResultCode.Success }));
    }

    [TestMethod]
    public void Gssapi_Rfc4752Flow_NegotiatesContextAndSecurityLayer()
    {
        var fakeContext = new FakeNegotiateContext(
            steps:
            [
                ([0xAA, 0xBB], NegotiateAuthenticationStatusCode.ContinueNeeded),
                ([], NegotiateAuthenticationStatusCode.Completed)
            ],
            mutuallyAuthenticated: true,
            unwrapResponse: [0x01, 0x00, 0x40, 0x00],
            wrapPrefix: [0xFF]);

        var options = new KerberosAuthOptions(
            ServicePrincipalName: "mqtt/broker.example.test",
            AuthorizationId: "telemetry",
            SendInitialTokenInConnect: true);

        using var auth = new KerberosGssapiAuthenticator(options, (_, _) => fakeContext);

        Assert.AreEqual("GSSAPI", auth.MethodName);

        // Initial token sent in CONNECT.
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, auth.CreateInitialData());

        // Server reply completes GSS context.
        var step1 = auth.ProcessServerChallenge([0xCC, 0xDD], MqttAuthenticateReasonCode.ContinueAuthentication, null);
        Assert.IsTrue(step1.ShouldSendResponse);
        Assert.IsFalse(step1.IsComplete);

        // Server sends wrapped 4-byte security-layer offer -> client unwraps and returns wrapped [0x01, 0x00, 0x00, 0x00, "telemetry"].
        var step2 = auth.ProcessServerChallenge([0xEE, 0x01], MqttAuthenticateReasonCode.ContinueAuthentication, null);
        Assert.IsTrue(step2.ShouldSendResponse);
        Assert.IsTrue(step2.IsComplete);

        var expectedPlain = new byte[] { 0x01, 0x00, 0x00, 0x00 }.Concat(Encoding.UTF8.GetBytes("telemetry")).ToArray();
        CollectionAssert.AreEqual(expectedPlain, fakeContext.LastWrappedInput);
        Assert.AreEqual(0xFF, step2.ResponseData![0]);
    }

    [TestMethod]
    public void Gssapi_UnsupportedSecurityLayerMask_ThrowsAuthenticationException()
    {
        var fakeContext = new FakeNegotiateContext(
            steps: [([0xAA], NegotiateAuthenticationStatusCode.Completed)],
            mutuallyAuthenticated: true,
            unwrapResponse: [0x04, 0x00, 0x40, 0x00]); // confidentiality-only, no 0x01 bit

        var options = new KerberosAuthOptions("mqtt/broker.example.test", SendInitialTokenInConnect: true);
        using var auth = new KerberosGssapiAuthenticator(options, (_, _) => fakeContext);
        _ = auth.CreateInitialData();

        Assert.ThrowsExactly<AuthenticationException>(() =>
            auth.ProcessServerChallenge([0x10, 0x20], MqttAuthenticateReasonCode.ContinueAuthentication, null));
    }

    static byte[] BuildGssInitialToken(byte[] oid, byte[] innerToken)
    {
        var oidTlv = new byte[2 + oid.Length];
        oidTlv[0] = 0x06;
        oidTlv[1] = (byte)oid.Length;
        Buffer.BlockCopy(oid, 0, oidTlv, 2, oid.Length);

        var contentLen = oidTlv.Length + innerToken.Length;
        var result = new byte[2 + contentLen];
        result[0] = 0x60;
        result[1] = (byte)contentLen;
        Buffer.BlockCopy(oidTlv, 0, result, 2, oidTlv.Length);
        Buffer.BlockCopy(innerToken, 0, result, 2 + oidTlv.Length, innerToken.Length);
        return result;
    }

    sealed class FakeNegotiateContext(
        IReadOnlyList<(byte[]? Blob, NegotiateAuthenticationStatusCode Status)> steps,
        bool mutuallyAuthenticated,
        byte[]? unwrapResponse = null,
        byte[]? wrapPrefix = null) : INegotiateAuthContext
    {
        int _index;

        public List<byte[]> ReceivedBlobs { get; } = [];

        public byte[]? LastWrappedInput { get; private set; }

        public bool IsAuthenticated { get; private set; }

        public bool IsMutuallyAuthenticated => IsAuthenticated && mutuallyAuthenticated;

        public (byte[]? OutgoingBlob, NegotiateAuthenticationStatusCode StatusCode) GetOutgoingBlob(ReadOnlySpan<byte> incomingBlob)
        {
            ReceivedBlobs.Add(incomingBlob.ToArray());
            var step = steps[Math.Min(_index++, steps.Count - 1)];
            if (step.Status == NegotiateAuthenticationStatusCode.Completed)
            {
                IsAuthenticated = true;
            }

            return step;
        }

        public byte[] Unwrap(ReadOnlySpan<byte> wrappedData) => unwrapResponse ?? [0x01, 0x00, 0x00, 0x00];

        public byte[] Wrap(ReadOnlySpan<byte> plaintext, bool requestEncryption)
        {
            LastWrappedInput = plaintext.ToArray();
            return wrapPrefix is null ? LastWrappedInput : [.. wrapPrefix, .. LastWrappedInput];
        }

        public void Dispose()
        {
        }
    }
}
