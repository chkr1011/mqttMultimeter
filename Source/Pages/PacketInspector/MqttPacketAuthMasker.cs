using System.Text;

namespace mqttMultimeter.Pages.PacketInspector;

public sealed record PacketMaskingResult(
    byte[] Buffer,
    bool WasMasked,
    string? AuthSummary);

/// <summary>
/// Inspects raw MQTT CONNECT and AUTH packets to extract human-readable AUTH metadata
/// and optionally mask sensitive credentials (passwords, PLAIN/OAUTHBEARER/JWT auth data)
/// without mutating packet framing or length.
/// </summary>
public static class MqttPacketAuthMasker
{
    const byte MaskByte = (byte)'*';

    public static PacketMaskingResult Process(byte[] rawBuffer, bool maskSensitiveCredentials)
    {
        ArgumentNullException.ThrowIfNull(rawBuffer);

        if (rawBuffer.Length < 2)
        {
            return new PacketMaskingResult(rawBuffer, false, null);
        }

        var packetType = rawBuffer[0] >> 4;
        return packetType switch
        {
            1 => ProcessConnectPacket(rawBuffer, maskSensitiveCredentials),
            15 => ProcessAuthPacket(rawBuffer, maskSensitiveCredentials),
            _ => new PacketMaskingResult(rawBuffer, false, null)
        };
    }

    static PacketMaskingResult ProcessConnectPacket(byte[] rawBuffer, bool maskSensitiveCredentials)
    {
        var copy = maskSensitiveCredentials ? (byte[])rawBuffer.Clone() : rawBuffer;
        var masked = false;

        try
        {
            var offset = 1;
            if (!TryReadVariableByteInteger(rawBuffer, ref offset, out _))
            {
                return new PacketMaskingResult(rawBuffer, false, null);
            }

            // Protocol Name
            if (!TryReadUtf8String(rawBuffer, ref offset, out _, out _, out _))
            {
                return new PacketMaskingResult(rawBuffer, false, null);
            }

            if (offset + 4 > rawBuffer.Length)
            {
                return new PacketMaskingResult(rawBuffer, false, null);
            }

            var protocolLevel = rawBuffer[offset++];
            var connectFlags = rawBuffer[offset++];
            offset += 2; // Keep Alive

            string? authMethod = null;
            var authDataStart = -1;
            var authDataLength = 0;

            if (protocolLevel == 5)
            {
                if (!TryReadVariableByteInteger(rawBuffer, ref offset, out var propertiesLength))
                {
                    return new PacketMaskingResult(rawBuffer, false, null);
                }

                var propsEnd = Math.Min(rawBuffer.Length, offset + propertiesLength);
                ScanPropertiesForAuth(rawBuffer, offset, propsEnd, out authMethod, out authDataStart, out authDataLength, out _);

                if (maskSensitiveCredentials && authDataStart >= 0 && authDataLength > 0 && IsSensitiveAuthMethod(authMethod))
                {
                    MaskRange(copy, authDataStart, authDataLength);
                    masked = true;
                }

                offset = propsEnd;
            }

            var hasWill = (connectFlags & 0x04) != 0;
            var hasPassword = (connectFlags & 0x40) != 0;
            var hasUserName = (connectFlags & 0x80) != 0;

            // Client Identifier
            if (!TrySkipBinaryData(rawBuffer, ref offset))
            {
                return new PacketMaskingResult(masked ? copy : rawBuffer, masked, BuildConnectSummary(authMethod, masked));
            }

            if (hasWill)
            {
                if (protocolLevel == 5)
                {
                    if (!TryReadVariableByteInteger(rawBuffer, ref offset, out var willPropsLen))
                    {
                        return new PacketMaskingResult(masked ? copy : rawBuffer, masked, BuildConnectSummary(authMethod, masked));
                    }

                    offset += willPropsLen;
                }

                if (!TrySkipBinaryData(rawBuffer, ref offset) || !TrySkipBinaryData(rawBuffer, ref offset))
                {
                    return new PacketMaskingResult(masked ? copy : rawBuffer, masked, BuildConnectSummary(authMethod, masked));
                }
            }

            if (hasUserName && !TrySkipBinaryData(rawBuffer, ref offset))
            {
                return new PacketMaskingResult(masked ? copy : rawBuffer, masked, BuildConnectSummary(authMethod, masked));
            }

            if (hasPassword && TryReadBinaryRange(rawBuffer, ref offset, out var pwStart, out var pwLength) && pwLength > 0)
            {
                if (maskSensitiveCredentials)
                {
                    MaskRange(copy, pwStart, pwLength);
                    masked = true;
                }
            }

            return new PacketMaskingResult(masked ? copy : rawBuffer, masked, BuildConnectSummary(authMethod, masked));
        }
        catch
        {
            return new PacketMaskingResult(rawBuffer, false, null);
        }
    }

    static PacketMaskingResult ProcessAuthPacket(byte[] rawBuffer, bool maskSensitiveCredentials)
    {
        var copy = maskSensitiveCredentials ? (byte[])rawBuffer.Clone() : rawBuffer;
        var masked = false;

        try
        {
            var offset = 1;
            if (!TryReadVariableByteInteger(rawBuffer, ref offset, out var remainingLength))
            {
                return new PacketMaskingResult(rawBuffer, false, null);
            }

            byte reasonCode = 0x00;
            string? authMethod = null;
            var authDataStart = -1;
            var authDataLength = 0;
            string? reasonString = null;

            if (remainingLength >= 1 && offset < rawBuffer.Length)
            {
                reasonCode = rawBuffer[offset++];
            }

            if (remainingLength >= 2 && offset < rawBuffer.Length && TryReadVariableByteInteger(rawBuffer, ref offset, out var propsLength))
            {
                var propsEnd = Math.Min(rawBuffer.Length, offset + propsLength);
                ScanPropertiesForAuth(rawBuffer, offset, propsEnd, out authMethod, out authDataStart, out authDataLength, out reasonString);

                if (maskSensitiveCredentials && authDataStart >= 0 && authDataLength > 0 && IsSensitiveAuthMethod(authMethod))
                {
                    MaskRange(copy, authDataStart, authDataLength);
                    masked = true;
                }
            }

            var reasonText = reasonCode switch
            {
                0x00 => "Success (0x00)",
                0x18 => "ContinueAuthentication (0x18)",
                0x19 => "ReAuthenticate (0x19)",
                _ => $"0x{reasonCode:X2}"
            };

            var parts = new List<string> { reasonText };
            if (!string.IsNullOrEmpty(authMethod))
            {
                parts.Add(authMethod);
            }

            if (authDataLength > 0)
            {
                parts.Add(masked ? $"{authDataLength} bytes [masked]" : $"{authDataLength} bytes");
            }

            if (!string.IsNullOrEmpty(reasonString))
            {
                parts.Add($"\"{reasonString}\"");
            }

            return new PacketMaskingResult(masked ? copy : rawBuffer, masked, string.Join(" · ", parts));
        }
        catch
        {
            return new PacketMaskingResult(rawBuffer, false, null);
        }
    }

    static string? BuildConnectSummary(string? authMethod, bool masked)
    {
        if (string.IsNullOrEmpty(authMethod) && !masked)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(authMethod))
        {
            return masked ? $"Auth: {authMethod} [credentials masked]" : $"Auth: {authMethod}";
        }

        return "Credentials masked";
    }

    static bool IsSensitiveAuthMethod(string? authMethod)
    {
        if (string.IsNullOrWhiteSpace(authMethod))
        {
            return true;
        }

        var normalized = authMethod.Trim().ToUpperInvariant();
        if (normalized.StartsWith("SCRAM-", StringComparison.Ordinal) ||
            normalized.StartsWith("GS2-", StringComparison.Ordinal) ||
            normalized is "GSSAPI" or "EXTERNAL")
        {
            return false;
        }

        return true;
    }

    static void ScanPropertiesForAuth(
        byte[] buffer,
        int start,
        int end,
        out string? authMethod,
        out int authDataStart,
        out int authDataLength,
        out string? reasonString)
    {
        authMethod = null;
        authDataStart = -1;
        authDataLength = 0;
        reasonString = null;

        var offset = start;
        while (offset < end)
        {
            var propertyId = buffer[offset++];
            switch (propertyId)
            {
                // 1-byte properties
                case 0x01 or 0x17 or 0x19 or 0x24 or 0x25 or 0x28 or 0x29 or 0x2A:
                    offset += 1;
                    break;
                // 2-byte properties
                case 0x13 or 0x21 or 0x22 or 0x23:
                    offset += 2;
                    break;
                // 4-byte properties
                case 0x02 or 0x11 or 0x18 or 0x27:
                    offset += 4;
                    break;
                // Variable byte integer
                case 0x0B:
                    if (!TryReadVariableByteInteger(buffer, ref offset, out _)) return;
                    break;
                // Authentication Method (UTF-8 string)
                case 0x15:
                    if (!TryReadUtf8String(buffer, ref offset, out authMethod, out _, out _)) return;
                    break;
                // Authentication Data (Binary data)
                case 0x16:
                    if (!TryReadBinaryRange(buffer, ref offset, out authDataStart, out authDataLength)) return;
                    break;
                // Reason String (UTF-8 string)
                case 0x1F:
                    if (!TryReadUtf8String(buffer, ref offset, out reasonString, out _, out _)) return;
                    break;
                // Other single UTF-8 string or binary data properties
                case 0x03 or 0x08 or 0x09 or 0x12 or 0x1A or 0x1C:
                    if (!TrySkipBinaryData(buffer, ref offset)) return;
                    break;
                // User property (UTF-8 string pair)
                case 0x26:
                    if (!TrySkipBinaryData(buffer, ref offset) || !TrySkipBinaryData(buffer, ref offset)) return;
                    break;
                default:
                    // Unknown property identifier; stop scanning safely.
                    return;
            }
        }
    }

    static bool TryReadVariableByteInteger(byte[] buffer, ref int offset, out int value)
    {
        value = 0;
        var multiplier = 1;
        for (var i = 0; i < 4; i++)
        {
            if (offset >= buffer.Length)
            {
                return false;
            }

            var encodedByte = buffer[offset++];
            value += (encodedByte & 0x7F) * multiplier;
            if ((encodedByte & 0x80) == 0)
            {
                return true;
            }

            multiplier *= 128;
        }

        return false;
    }

    static bool TryReadBinaryRange(byte[] buffer, ref int offset, out int dataStart, out int dataLength)
    {
        dataStart = -1;
        dataLength = 0;

        if (offset + 2 > buffer.Length)
        {
            return false;
        }

        dataLength = (buffer[offset] << 8) | buffer[offset + 1];
        offset += 2;

        if (offset + dataLength > buffer.Length)
        {
            return false;
        }

        dataStart = offset;
        offset += dataLength;
        return true;
    }

    static bool TryReadUtf8String(byte[] buffer, ref int offset, out string? value, out int dataStart, out int dataLength)
    {
        value = null;
        if (!TryReadBinaryRange(buffer, ref offset, out dataStart, out dataLength))
        {
            return false;
        }

        value = Encoding.UTF8.GetString(buffer, dataStart, dataLength);
        return true;
    }

    static bool TrySkipBinaryData(byte[] buffer, ref int offset)
    {
        return TryReadBinaryRange(buffer, ref offset, out _, out _);
    }

    static void MaskRange(byte[] buffer, int start, int length)
    {
        for (var i = 0; i < length; i++)
        {
            buffer[start + i] = MaskByte;
        }
    }
}
