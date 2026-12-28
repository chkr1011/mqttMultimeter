---
title: MQTT Payload Viewer — JSON, Hex, MessagePack & Sparkplug B
description: Auto-detect and inspect MQTT payloads across 14 built-in formats including JSON, XML, MessagePack, Sparkplug B, Base64, images, and a RAW Hex viewer with an 18-field Data Inspector.
ogImage: screenshots/payload-raw-hex.png
---

# Payload Previews & Hex Inspector

The payload inspector is shared across Topic Explorer, Inflight, Correlation Data, and Packet Inspection. It detects common formats automatically and lets you inspect raw bytes when text views are not enough.

<div class="rider-grid">
<div class="rider-card">
<div>

### Auto format detection and JSON / XML preview

In **Auto** mode, mqttMultimeter checks enabled JavaScript `PayloadDecoder` scripts first. If none matches, it inspects the bytes and picks the best view:

- **Picture** for PNG, JPEG, GIF, WebP, and BMP
- **RAW** for binary or non-UTF-8 data
- **JSON** or **XML** with pretty-printing and syntax highlighting
- **UTF-8** for plain text

A small badge next to the format selector shows which format was detected. You can also toggle **Unwrap Base64** to decode Base64-wrapped payloads before formatting, toggle word wrap, copy text, or save raw bytes to a `.bin` file.

</div>

![Auto-detected JSON payload preview](/screenshots/payload-json-auto.png)

</div>
<div class="rider-card">
<div>

### RAW Hex viewer and Data Inspector

Switch the format dropdown to **RAW** (or open a binary payload in Auto mode) to inspect bytes directly in the three-column Hex viewer: **Offset**, 16-byte **Hex**, and **ASCII** with synchronized cursor selection.

Click any byte to decode it live in the **Data Inspector** below:

- `Length`, `Offset`, `Remaining`, `Hexadecimal`, `Binary` (dotted nibbles), `Boolean`
- `Int8`, `Int16`, `UInt16`, `Int32`, `UInt32`, `Int64`, `UInt64`
- `ASCII`, `UTF-8`, `UTF-32`, `Float` (32-bit), `Double` (64-bit)

</div>

![RAW HexBox and Data Inspector](/screenshots/payload-raw-hex.png)

</div>
</div>

## Built-in Formats

| Format | Description |
|---|---|
| `Auto` | Runs enabled JS payload decoders, then auto-detects Picture, RAW, JSON, XML, or UTF-8 |
| `JSON` | Formats and syntax-highlights JSON (including full Unicode / CJK characters) |
| `XML` | Pretty-prints and syntax-highlights XML documents |
| `MessagePack as JSON` | Decodes MessagePack binary payloads and displays them as formatted JSON |
| `Sparkplug B` | Decodes Eclipse Tahu Sparkplug B Protobuf payloads to formatted JSON |
| `Picture` | Renders embedded image bytes (PNG, JPEG, GIF, WebP, BMP) |
| `RAW` | Opens the Hex viewer and 18-field Data Inspector |
| `UTF-8` / `ASCII` / `Unicode` / `UTF-32` | Decodes raw bytes using the selected text encoding |
| `Base64` / `HEX` / `Binary` | Displays encoded byte representations |
| `Script: <Name>` | Custom output from any enabled JavaScript [Payload Decoder](/features/scripting) |
