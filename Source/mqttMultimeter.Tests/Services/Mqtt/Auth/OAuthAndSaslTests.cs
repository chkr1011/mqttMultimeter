using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt.Auth;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Services.Mqtt.Auth;

[TestClass]
public sealed class OAuthAndSaslTests
{
    [TestMethod]
    public void OAuthBearer_FormatsRfc7628PayloadAndHandlesErrorChallenge()
    {
        using var auth = new OAuthBearerAuthenticator(
            accessToken: "eyJ.test.token",
            authorizationId: "device-42",
            host: "broker.example.test",
            port: 8883);

        var initial = Encoding.UTF8.GetString(auth.CreateInitialData());
        Assert.AreEqual(
            "n,a=device-42,\u0001host=broker.example.test\u0001port=8883\u0001auth=Bearer eyJ.test.token\u0001\u0001",
            initial);

        var errorJson = """{"status":"invalid_token","scope":"mqtt:publish"}""";
        var step = auth.ProcessServerChallenge(
            Encoding.UTF8.GetBytes(errorJson),
            MqttAuthenticateReasonCode.ContinueAuthentication,
            null);

        Assert.IsTrue(step.ShouldSendResponse);
        CollectionAssert.AreEqual(new byte[] { 0x01 }, step.ResponseData);

        var ex = Assert.ThrowsExactly<AuthenticationException>(() =>
            auth.VerifyConnectResult(new MqttClientConnectResult { ResultCode = MqttClientConnectResultCode.NotAuthorized }));
        Assert.Contains("invalid_token", ex.Message);
    }

    [TestMethod]
    public void SaslPlainAndExternal_ProduceRfcCompliantPayloads()
    {
        using var plain = new SaslPlainAuthenticator("alice", "s3cr3t", "admin");
        CollectionAssert.AreEqual(
            Encoding.UTF8.GetBytes("admin\0alice\0s3cr3t"),
            plain.CreateInitialData());

        using var externalWithAuthz = new SaslExternalAuthenticator("cn=sensor-01");
        CollectionAssert.AreEqual(
            Encoding.UTF8.GetBytes("cn=sensor-01"),
            externalWithAuthz.CreateInitialData());

        using var externalEmpty = new SaslExternalAuthenticator();
        Assert.IsEmpty(externalEmpty.CreateInitialData());
    }

    [TestMethod]
    public void JwtTokenInspector_DecodesClaimsWithoutExposingSignature()
    {
        var now = new DateTimeOffset(2026, 12, 27, 18, 0, 0, TimeSpan.Zero);
        var exp = now.AddMinutes(30).ToUnixTimeSeconds();
        var iat = now.AddMinutes(-5).ToUnixTimeSeconds();

        var jwt = BuildSampleJwt(
            headerJson: """{"alg":"RS256","typ":"JWT","kid":"key-99"}""",
            payloadJson: $$$"""{"iss":"https://idp.example.test","sub":"device-7","aud":["mqtt-broker","telemetry"],"exp":{{{exp}}},"iat":{{{iat}}},"scope":"mqtt:read mqtt:write","realm_access":{"roles":["publisher","subscriber"]}}""",
            signatureSegment: "SUPER_SECRET_RAW_SIGNATURE_NEVER_EXPOSE");

        Assert.IsTrue(JwtTokenInspector.TryInspect($"Bearer {jwt}", out var result));
        Assert.IsNotNull(result);
        Assert.AreEqual("RS256", result.Algorithm);
        Assert.AreEqual("key-99", result.KeyId);
        Assert.AreEqual("https://idp.example.test", result.Issuer);
        Assert.AreEqual("device-7", result.Subject);
        Assert.AreEqual("mqtt-broker, telemetry", result.AudiencesDisplay);
        Assert.AreEqual("mqtt:read, mqtt:write", result.ScopesDisplay);
        Assert.AreEqual("publisher, subscriber", result.RolesDisplay);
        Assert.AreEqual(JwtValidityStatus.Valid, result.GetValidityStatus(now));
        Assert.AreEqual("Expires in 30m 0s", result.FormatExpiryCountdown(now));

        // Signature must NEVER appear in formatted output or claims.
        Assert.DoesNotContain("SUPER_SECRET_RAW_SIGNATURE_NEVER_EXPOSE", result.FormattedHeaderJson);
        Assert.DoesNotContain("SUPER_SECRET_RAW_SIGNATURE_NEVER_EXPOSE", result.FormattedPayloadJson);
        Assert.IsFalse(result.PayloadClaims.Any(c => c.Value.Contains("SUPER_SECRET_RAW_SIGNATURE_NEVER_EXPOSE", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task OAuth2TokenService_ClientCredentials_CachesInMemoryAndRefreshesWhenNearExpiry()
    {
        var currentTime = new DateTimeOffset(2026, 12, 27, 18, 0, 0, TimeSpan.Zero);
        var callCount = 0;
        var jwt1 = BuildSampleJwt("""{"alg":"RS256","typ":"JWT"}""", $$"""{"sub":"svc-1","exp":{{currentTime.AddSeconds(300).ToUnixTimeSeconds()}}}""", "sig1");
        var jwt2 = BuildSampleJwt("""{"alg":"RS256","typ":"JWT"}""", $$"""{"sub":"svc-1","exp":{{currentTime.AddSeconds(900).ToUnixTimeSeconds()}}}""", "sig2");

        var handler = new FakeHttpMessageHandler(req =>
        {
            callCount++;
            Assert.IsNotNull(req.Headers.Authorization);
            Assert.AreEqual("Basic", req.Headers.Authorization.Scheme);
            var token = callCount == 1 ? jwt1 : jwt2;
            var json = $$"""{"access_token":"{{token}}","token_type":"Bearer","expires_in":300,"scope":"mqtt:pub"}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var service = new OAuth2TokenService(httpClient, () => currentTime);

        var connectionId = Guid.NewGuid();
        var request = new OAuth2TokenRequest(
            GrantType: OAuth2GrantType.ClientCredentials,
            TokenEndpoint: "https://idp.example.test/oauth/token",
            ClientId: "client-a",
            ClientSecret: "secret-a",
            Scope: "mqtt:pub",
            Audience: "broker",
            UserName: string.Empty,
            Password: string.Empty,
            StaticToken: string.Empty,
            ClientAuthMethod: OAuth2ClientAuthMethod.ClientSecretBasic,
            RefreshLeadSeconds: 60);

        var first = await service.GetOrAcquireTokenAsync(connectionId, request);
        Assert.AreEqual(jwt1, first.AccessToken);
        Assert.AreEqual(1, callCount);

        // Within cache window -> returns cached token without HTTP call.
        currentTime = currentTime.AddSeconds(120);
        var cached = await service.GetOrAcquireTokenAsync(connectionId, request);
        Assert.AreEqual(jwt1, cached.AccessToken);
        Assert.AreEqual(1, callCount);

        // Within lead time (250s elapsed out of 300s, lead=60s) -> acquires fresh token.
        currentTime = currentTime.AddSeconds(130);
        var refreshed = await service.GetOrAcquireTokenAsync(connectionId, request);
        Assert.AreEqual(jwt2, refreshed.AccessToken);
        Assert.AreEqual(2, callCount);
    }

    [TestMethod]
    public async Task OAuth2ProactiveReAuthMonitor_SendsReAuthenticatePacketBeforeExpiry()
    {
        var now = new DateTimeOffset(2026, 12, 27, 18, 0, 0, TimeSpan.Zero);
        var initialToken = new OAuth2TokenSnapshot(
            AccessToken: "old-token",
            TokenType: "Bearer",
            AcquiredAtUtc: now,
            ExpiresAtUtc: now.AddSeconds(1),
            Scope: null,
            JwtInspection: null);

        var freshToken = new OAuth2TokenSnapshot(
            AccessToken: "new-token",
            TokenType: "Bearer",
            AcquiredAtUtc: now.AddSeconds(5),
            ExpiresAtUtc: now.AddHours(1),
            Scope: null,
            JwtInspection: null);

        var sentPackets = new List<MqttEnhancedAuthenticationExchangeData>();
        OAuth2TokenSnapshot? notifiedToken = null;
        using var cts = new CancellationTokenSource();

        await OAuth2ProactiveReAuthMonitor.RunAsync(
            isConnected: () => true,
            sendReAuthAsync: (data, _) =>
            {
                sentPackets.Add(data);
                cts.Cancel();
                return Task.CompletedTask;
            },
            acquireFreshTokenAsync: _ => Task.FromResult(freshToken),
            buildReAuthData: t => Encoding.UTF8.GetBytes(t.AccessToken),
            initialToken: initialToken,
            refreshLeadTime: TimeSpan.FromSeconds(60),
            onTokenRefreshed: t => notifiedToken = t,
            onRefreshFailed: null,
            logger: NullLogger.Instance,
            cancellationToken: cts.Token,
            utcNow: () => now);

        Assert.HasCount(1, sentPackets);
        Assert.AreEqual(MqttAuthenticateReasonCode.ReAuthenticate, sentPackets[0].ReasonCode);
        Assert.AreEqual("new-token", Encoding.UTF8.GetString(sentPackets[0].AuthenticationData));
        Assert.AreSame(freshToken, notifiedToken);
    }

    static string BuildSampleJwt(string headerJson, string payloadJson, string signatureSegment)
    {
        return $"{Base64Url(headerJson)}.{Base64Url(payloadJson)}.{signatureSegment}";
    }

    static string Base64Url(string text) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
