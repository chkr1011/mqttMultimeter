namespace mqttMultimeter.Pages.PacketInspector;

internal static class PacketControlTypeFormatter
{
    static readonly string[] ControlPacketTypes =
    [
        "UNKNOWN",
        "CONNECT (01)",
        "CONNACK (02)",
        "PUBLISH (03)",
        "PUBACK (04)",
        "PUBREC (05)",
        "PUBREL (06)",
        "PUBCOMP (07)",
        "SUBSCRIBE (08)",
        "SUBACK (09)",
        "UNSUBSCRIBE (10)",
        "UNSUBACK (11)",
        "PINGREQ (12)",
        "PINGRESP (13)",
        "DISCONNECT (14)",
        "AUTH (15)"
    ];

    public static string Format(ReadOnlySpan<byte> packetBuffer)
    {
        if (packetBuffer.IsEmpty)
        {
            return "UNKNOWN";
        }

        var controlType = packetBuffer[0] >> 4;
        return (uint)controlType < (uint)ControlPacketTypes.Length
            ? ControlPacketTypes[controlType]
            : "UNKNOWN";
    }
}
