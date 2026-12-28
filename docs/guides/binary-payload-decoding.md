---
title: Decoding Binary, MessagePack & Sparkplug B MQTT Payloads
description: How to inspect raw binary MQTT frames with HexBox, decode MessagePack and Sparkplug B payloads, and write custom JavaScript Payload Decoders with an offline test sandbox.
ogImage: screenshots/scripts-decoder-sandbox.png
---

# Decoding Binary, MessagePack & Sparkplug B Payloads

Not every IoT device sends JSON. Firmware and industrial gateways frequently publish raw structs, Base64-wrapped frames, MessagePack, or Sparkplug B Protobuf payloads.

## Built-in binary formats

In **Topic Explorer** or **Inflight**, open the **Format** dropdown in the payload inspector:

- **Auto:** Detects JSON, XML, images (PNG/JPEG/GIF/WebP/BMP), or switches to **RAW** for binary bytes.
- **RAW:** Displays Offset, 16-byte Hex, and ASCII panes side by side. Click any byte to decode `Int8`..`UInt64`, `Float`, `Double`, `Binary`, `ASCII`, and `UTF-8`/`UTF-32` in the 18-field **Data Inspector**.
- **MessagePack as JSON:** Converts MessagePack payloads into syntax-highlighted JSON.
- **Sparkplug B:** Decodes Eclipse Tahu Sparkplug B Protobuf payloads into formatted JSON.
- **Unwrap Base64:** Enable this checkbox when a broker or gateway wraps binary/JSON bytes inside Base64.

![RAW Hex viewer and 18-field Data Inspector](/screenshots/payload-raw-hex.png)

## Writing a custom JavaScript Payload Decoder

For proprietary binary sensor frames, open **Scripts**, click **Templates**, and load **Payload Decoder: Binary Environmental Sensor** as a starting point:

```js
// Expected 6-byte little-endian binary frame:
// [0..1] Int16  temperature * 100 (°C)
// [2..3] Uint16 humidity * 100 (%RH)
// [4]    Uint8  battery (%)
// [5]    Uint8  status bitmask
if (message.bytes.length < 6) {
  return null; // Pass through to built-in format detection
}

const view = new DataView(message.bytes.buffer);
return {
  deviceTopic: message.topic,
  temperatureC: view.getInt16(0, true) / 100,
  humidityPct: view.getUint16(2, true) / 100,
  batteryPct: view.getUint8(4),
  online: (view.getUint8(5) & 0x01) !== 0
};
```

1. Set a **Topic filter** (e.g. `sensors/+/raw`).
2. Switch to **Test Sandbox & Output**, pick **HEX bytes**, enter a sample frame, and click **Test Hook** to verify the decoded JSON offline.
3. Check **Enabled**. Incoming messages on matching topics are now decoded automatically in **Auto** mode (and selectable manually as `Script: <Name>`).

![Binary Payload Decoder and Test Sandbox](/screenshots/scripts-decoder-sandbox.png)

## Related Features

- [Payload Previews & Hex Inspector](/features/payload-inspection)
- [JavaScript Scripting & Automation](/features/scripting)
