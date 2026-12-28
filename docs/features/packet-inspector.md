---
title: MQTT Packet Inspector — Raw Wire Packets & Credential Masking
description: Capture raw MQTT control packets (CONNECT, CONNACK, PUBLISH, SUBSCRIBE, AUTH) on the wire with automatic credential masking and byte-level Hex inspection.
ogImage: screenshots/packet-list-masking.png
---

# Packet Inspector & Diagnostics

When payload-level views are not enough, Packet Inspector records the raw MQTT control packets sent and received on the wire.

<div class="rider-split">

![Packet Inspector wire packet list with credential masking](/screenshots/packet-list-masking.png)

<div>

### Raw MQTT wire packets and credential masking

Turn on recording before connecting to capture the full `CONNECT`, `AUTH`, and `CONNACK` handshake, followed by every `SUBSCRIBE`, `SUBACK`, `PUBLISH`, `PUBACK`, `PINGREQ`, `PINGRESP`, and `DISCONNECT` packet.

**Mask credentials** is enabled by default. It overwrites passwords and sensitive auth tokens (`PLAIN`, `OAUTHBEARER`, `JWT`, custom methods) in-place with `*` while keeping packet lengths and framing intact. Challenge-response methods like `SCRAM` and `Kerberos` remain readable for protocol debugging.

</div>
</div>

<div class="rider-split reverse">
<div>

### Packet byte-level inspection

Select any packet to inspect its raw bytes in the built-in Hex viewer and 18-field Data Inspector, or save the packet's raw bytes to a `.bin` file.

For `CONNECT` and `AUTH` packets, the header also shows a short summary of the reason code, authentication method, and data size.

</div>

![Packet Detail HexBox and Data Inspector](/screenshots/packet-detail-hex.png)

</div>

## Status Bar, Log & Settings

- **Live status bar counters:** Always-visible counts for `received`, `Notified`, `Buffered`, and `Dropped` messages (highlighted when overload dropping is active), plus quick connect/disconnect, connection switcher, theme toggle, and update badge.
- **Application Log:** Records internal MQTTnet diagnostic events with color-coded severity badges (`Information`, `Warning`, `Error`, `Verbose`) and exception tooltips.
- **Settings & Updates:** Switch between Dark and Light themes and toggle automatic GitHub release checks on startup.
