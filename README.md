<p align="center">
  <img src="docs/public/logo.png" width="128" alt="mqttMultimeter logo">
</p>

<h1 align="center">mqttMultimeter</h1>

<p align="center">
  Free cross-platform MQTT client for testing, inspecting, and troubleshooting MQTT brokers and devices.
</p>

<p align="center">
  <a href="https://github.com/chkr1011/mqttMultimeter/releases"><img src="https://img.shields.io/github/downloads/chkr1011/mqttMultimeter/total?color=green" alt="Downloads"></a>
  <a href="https://github.com/chkr1011/mqttMultimeter/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/chkr1011/mqttMultimeter/ci.yml?branch=main" alt="CI"></a>
  <a href="https://chkr1011.github.io/mqttMultimeter/"><img src="https://img.shields.io/badge/Docs-GitHub%20Pages-2563EB" alt="Documentation"></a>
  <a href="https://raw.githubusercontent.com/chkr1011/mqttMultimeter/main/LICENSE"><img src="https://img.shields.io/badge/License-MIT-green.svg" alt="License: MIT"></a>
</p>

**mqttMultimeter** is built on [MQTTnet](https://github.com/dotnet/MQTTnet) and [Avalonia](https://avaloniaui.net/). It runs as a self-contained app on Windows, Linux, macOS, and Raspberry Pi OS without needing a separate .NET runtime.

Full documentation, feature guides, and practical walkthroughs (including [Home Assistant & Zigbee2MQTT debugging](https://chkr1011.github.io/mqttMultimeter/guides/home-assistant-zigbee2mqtt) and [Mosquitto `$SYS` monitoring](https://chkr1011.github.io/mqttMultimeter/guides/mosquitto-sys-monitoring)) are available at **[chkr1011.github.io/mqttMultimeter](https://chkr1011.github.io/mqttMultimeter/)**.

---

## Features

- **Topic Explorer** — Browse live traffic in a topic tree with substring, wildcard, and regex search, payload filtering, muted subtrees, message history, inline Diff & Plot actions, and recursive retained cleanup with backup export. [See more...](https://chkr1011.github.io/mqttMultimeter/features/topic-explorer)
- **Live Payload Charts** — Plot live numeric payloads, auto-detected JSON fields, custom Json.NET JSONPath expressions, and boolean/discrete states on interactive Dual-Y charts with zoom/pan, LTTB downsampling, saved multi-chart workspaces, series color picker, CSV/PNG export, and synchronized Message History with MQTT 5.0 User Properties inspection. [See more...](https://chkr1011.github.io/mqttMultimeter/features/payload-charts)
- **Payload Diff View** — Compare consecutive messages, pin a fixed baseline, or diff any two messages in Topic Explorer and Inflight across Side-by-Side, Unified, Semantic JSON Delta (with persisted ignored volatile fields like `timestamp` or `last_seen`), and binary HEX modes. [See more...](https://chkr1011.github.io/mqttMultimeter/features/payload-diff)
- **Payload Previews & Hex Inspector** — Auto-detect JSON, XML, images, or binary data. Includes 14 built-in viewers (JSON, XML, MessagePack, Sparkplug B, Base64 unwrapping, Picture, UTF-8/16/32) and a RAW Hex viewer with an 18-field Data Inspector. [See more...](https://chkr1011.github.io/mqttMultimeter/features/payload-inspection)
- **Broker Dashboard (`$SYS`) & Traffic Profiler** — Watch `$SYS` broker metrics with sparklines and detachable detail charts, or profile live inbound/outbound rates, bandwidth, rate spikes, and top topics on any broker. [See more...](https://chkr1011.github.io/mqttMultimeter/features/broker-dashboard)
- **Inflight Messages** — Follow incoming and outgoing traffic in one timeline. Filter by topic, payload, QoS, retain state, user properties, or time range, tag subscriptions by color, pin rows, link MQTT 5.0 request/response pairs, and export/import captures. [See more...](https://chkr1011.github.io/mqttMultimeter/features/inflight)
- **Connections, TLS & Enhanced Auth** — Connect over TCP or WebSocket using MQTT 5.0, 3.1.1, or 3.1.0. Supports SCRAM, Kerberos, OAuth2/JWT with proactive re-auth, mTLS certificate chains, broker TLS inspection, OS key store secrets, `${ENV_VAR}` placeholders, and JSON profile export/import. [See more...](https://chkr1011.github.io/mqttMultimeter/features/connections-security)
- **Publish & Subscribe** — Save reusable publish items and subscription profiles with JSON/XML syntax highlighting, MQTT 5.0 properties, subscription color tags, and full `PUBACK` / `SUBACK` responses. [See more...](https://chkr1011.github.io/mqttMultimeter/features/publish-subscribe)
- **JavaScript Scripting** — Run sandboxed JS workflows, custom binary payload decoders, publish pre-processors, and mock device auto-responders with IntelliSense, built-in templates, and an offline test sandbox. [See more...](https://chkr1011.github.io/mqttMultimeter/features/scripting)
- **Packet Inspector & Diagnostics** — Capture raw MQTT control packets on the wire (`CONNECT` through `AUTH`) with automatic credential masking, live throughput counters in the status bar, application logging, and Dark/Light themes. [See more...](https://chkr1011.github.io/mqttMultimeter/features/packet-inspector)

---

## Screenshots

### Topic Explorer

<p align="center">
  <img src="docs/public/screenshots/readme/TopicExplorer.png" alt="Topic Explorer showing live topic tree, message history, and JSON preview">
</p>

### Live Payload Charts

<p align="center">
  <img src="docs/public/screenshots/readme/PayloadCharts.png" alt="Live Payload Charts plotting house power and PC smart plug power on Dual Y-Axes">
</p>

### Payload Diff View

<p align="center">
  <img src="docs/public/screenshots/readme/PayloadDiff.png" alt="Side-by-Side Payload Diff comparing JSON messages with pinned baseline and ignored volatile fields">
</p>

### Broker Dashboard (`$SYS`) & Live Traffic Profiler

<p align="center">
  <img src="docs/public/screenshots/readme/BrokerDashboard.png" alt="Broker Dashboard with $SYS KPI cards and sparklines">
</p>

<p align="center">
  <img src="docs/public/screenshots/readme/TrafficProfiler.png" alt="Live Traffic Profiler with rate graphs and top topics leaderboard">
</p>

### JSON & RAW Hex Previews

<table>
  <tr>
    <td width="50%">
      <img src="docs/public/screenshots/readme/JsonPreview.png" alt="Auto-detected JSON payload preview with syntax highlighting">
    </td>
    <td width="50%">
      <img src="docs/public/screenshots/readme/RawHexPreview.png" alt="RAW Hex viewer with synchronized ASCII pane and Data Inspector">
    </td>
  </tr>
</table>

---

## Supported Platforms

| OS              | x86 | x64 | ARM | ARM64 | Packages          |
|-----------------|-----|-----|-----|-------|-------------------|
| Windows         |  x  |  x  |     |   x   | `.zip`            |
| Linux           |     |  x  |  x  |   x   | `.zip`, `.AppImage` |
| macOS           |     |  x  |     |   x   | `.zip`            |
| Raspberry Pi OS |     |     |  x  |   x   | `.zip`, `.AppImage` |

Download binaries from [GitHub Releases](https://github.com/chkr1011/mqttMultimeter/releases). For platform-specific startup instructions (including Linux AppImage and macOS Gatekeeper steps), see [Getting Started](https://chkr1011.github.io/mqttMultimeter/getting-started).

## Supported MQTT Versions

- 5.0.0
- 3.1.1
- 3.1.0

## Update Checks

On startup, mqttMultimeter checks the GitHub Releases API (`api.github.com`) for newer versions. You can disable this in **Settings** or by setting `MQTT_MULTIMETER_DISABLE_UPDATE_CHECK=1` (disabled automatically in Flatpak builds).
