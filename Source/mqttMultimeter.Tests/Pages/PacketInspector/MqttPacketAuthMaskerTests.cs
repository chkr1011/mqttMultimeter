using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.PacketInspector;

namespace mqttMultimeter.Tests.Pages.PacketInspector;

[TestClass]
public sealed class MqttPacketAuthMaskerTests
{
    [TestMethod]
    public void Process_ConnectPacketWithPassword_MasksPasswordWhilePreservingPacketLength()
    {
        var packet = BuildMqtt5ConnectPacket(
            clientId: "client-1",
            userName: "alice",
            password: "super-secret-password",
            authMethod: null,
            authData: null);

        var result = MqttPacketAuthMasker.Process(packet, maskSensitiveCredentials: true);

        Assert.IsTrue(result.WasMasked);
        Assert.HasCount(packet.Length, result.Buffer);
        var rendered = Encoding.UTF8.GetString(result.Buffer);
        Assert.DoesNotContain("super-secret-password", rendered);
        Assert.Contains("alice", rendered);
        Assert.Contains("*********************", rendered);

        // Original buffer must not be mutated.
        Assert.Contains("super-secret-password", Encoding.UTF8.GetString(packet));
    }

    [TestMethod]
    public void Process_AuthPacketScramSha256_KeepsWireDataVisibleAndExtractsSummary()
    {
        var scramData = Encoding.UTF8.GetBytes("r=clientnonce+servernonce,s=c2FsdA==,i=4096");
        var packet = BuildMqtt5AuthPacket(reasonCode: 0x18, authMethod: "SCRAM-SHA-256", authData: scramData);

        var result = MqttPacketAuthMasker.Process(packet, maskSensitiveCredentials: true);

        Assert.IsFalse(result.WasMasked);
        Assert.IsNotNull(result.AuthSummary);
        Assert.Contains("ContinueAuthentication (0x18)", result.AuthSummary);
        Assert.Contains("SCRAM-SHA-256", result.AuthSummary);
        Assert.Contains("clientnonce+servernonce", Encoding.UTF8.GetString(result.Buffer));
    }

    [TestMethod]
    public void Process_AuthPacketOAuthBearerReAuth_MasksBearerTokenAndExtractsSummary()
    {
        var bearerPayload = Encoding.UTF8.GetBytes("n,,\u0001auth=Bearer eyJ-secret-token\u0001\u0001");
        var packet = BuildMqtt5AuthPacket(reasonCode: 0x19, authMethod: "OAUTHBEARER", authData: bearerPayload);

        var result = MqttPacketAuthMasker.Process(packet, maskSensitiveCredentials: true);

        Assert.IsTrue(result.WasMasked);
        Assert.IsNotNull(result.AuthSummary);
        Assert.Contains("ReAuthenticate (0x19)", result.AuthSummary);
        Assert.Contains("OAUTHBEARER", result.AuthSummary);
        Assert.Contains("[masked]", result.AuthSummary);
        Assert.DoesNotContain("eyJ-secret-token", Encoding.UTF8.GetString(result.Buffer));
    }

    [TestMethod]
    public void Process_MaskDisabled_PreservesRawPacket()
    {
        var bearerPayload = Encoding.UTF8.GetBytes("eyJ-raw-token");
        var packet = BuildMqtt5AuthPacket(reasonCode: 0x19, authMethod: "JWT", authData: bearerPayload);

        var result = MqttPacketAuthMasker.Process(packet, maskSensitiveCredentials: false);

        Assert.IsFalse(result.WasMasked);
        Assert.Contains("eyJ-raw-token", Encoding.UTF8.GetString(result.Buffer));
    }

    static byte[] BuildMqtt5ConnectPacket(string clientId, string userName, string password, string? authMethod, byte[]? authData)
    {
        using var body = new MemoryStream();
        WriteLengthPrefixed(body, "MQTT"u8);
        body.WriteByte(5); // Protocol Level 5
        body.WriteByte(0xC2); // CleanStart + UserName + Password
        body.WriteByte(0x00);
        body.WriteByte(0x3C); // KeepAlive 60

        using var props = new MemoryStream();
        if (!string.IsNullOrEmpty(authMethod))
        {
            props.WriteByte(0x15);
            WriteLengthPrefixed(props, Encoding.UTF8.GetBytes(authMethod));
        }

        if (authData is { Length: > 0 })
        {
            props.WriteByte(0x16);
            WriteLengthPrefixed(props, authData);
        }

        WriteVarInt(body, (int)props.Length);
        body.Write(props.ToArray());

        WriteLengthPrefixed(body, Encoding.UTF8.GetBytes(clientId));
        WriteLengthPrefixed(body, Encoding.UTF8.GetBytes(userName));
        WriteLengthPrefixed(body, Encoding.UTF8.GetBytes(password));

        var payload = body.ToArray();
        using var packet = new MemoryStream();
        packet.WriteByte(0x10); // CONNECT
        WriteVarInt(packet, payload.Length);
        packet.Write(payload);
        return packet.ToArray();
    }

    static byte[] BuildMqtt5AuthPacket(byte reasonCode, string authMethod, byte[] authData)
    {
        using var props = new MemoryStream();
        props.WriteByte(0x15);
        WriteLengthPrefixed(props, Encoding.UTF8.GetBytes(authMethod));
        props.WriteByte(0x16);
        WriteLengthPrefixed(props, authData);
        var propsBytes = props.ToArray();

        using var body = new MemoryStream();
        body.WriteByte(reasonCode);
        WriteVarInt(body, propsBytes.Length);
        body.Write(propsBytes);
        var bodyBytes = body.ToArray();

        using var packet = new MemoryStream();
        packet.WriteByte(0xF0); // AUTH
        WriteVarInt(packet, bodyBytes.Length);
        packet.Write(bodyBytes);
        return packet.ToArray();
    }

    static void WriteLengthPrefixed(Stream stream, ReadOnlySpan<byte> data)
    {
        stream.WriteByte((byte)(data.Length >> 8));
        stream.WriteByte((byte)(data.Length & 0xFF));
        stream.Write(data);
    }

    static void WriteVarInt(Stream stream, int value)
    {
        do
        {
            var encoded = value % 128;
            value /= 128;
            if (value > 0)
            {
                encoded |= 0x80;
            }

            stream.WriteByte((byte)encoded);
        } while (value > 0);
    }
}
