---
layout: home

hero:
  name: mqttMultimeter
  text: The diagnostic tool for MQTT
  tagline: Inspect topics, decode payloads, watch broker metrics, and script MQTT workflows on Windows, Linux, and macOS.
  image:
    src: /logo.png
    alt: mqttMultimeter logo
  actions:
    - theme: brand
      text: Getting Started
      link: /getting-started
    - theme: alt
      text: Download Releases
      link: https://github.com/chkr1011/mqttMultimeter/releases
    - theme: alt
      text: GitHub
      link: https://github.com/chkr1011/mqttMultimeter
---

<div class="rider-grid">
<div class="rider-card">
<div>

### Topic Explorer

Browse live broker traffic as a topic tree. Search by substring, MQTT wildcard, or regex, mute noisy branches, and clean up retained messages with a backup export.

[See more →](/features/topic-explorer)

</div>

![Topic Explorer tree and filter bar](/screenshots/te-tree-filter.png)

</div>
<div class="rider-card">
<div>

### Broker Dashboard & Traffic Profiler

Track `$SYS` broker metrics with sparklines and zoomable detail charts. Switch to the Live Traffic Profiler to find your busiest topics and catch rate spikes.

[See more →](/features/broker-dashboard)

</div>

![Broker Dashboard KPI cards](/screenshots/dash-sys-kpis.png)

</div>
</div>

<div class="rider-split">

![Payload JSON and RAW Hex inspection](/screenshots/payload-raw-hex.png)

<div>

### Payload Previews & Hex Inspector

Auto-detect JSON, XML, images, or binary payloads. Switch between 14 built-in viewers including MessagePack, Sparkplug B, Base64 unwrapping, and a synchronized Hex + ASCII view with an 18-field Data Inspector.

[See more →](/features/payload-inspection)

</div>
</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Inflight Timeline & Filters

Follow incoming and outgoing messages in one timeline. Tag subscriptions by color, pin important messages, jump between MQTT 5.0 request/response pairs, and save filter presets.

[See more →](/features/inflight)

</div>

![Inflight color-tagged message list](/screenshots/inflight-color-list.png)

</div>
<div class="rider-card">
<div>

### JavaScript Scripting & Hooks

Automate MQTT test flows, decode custom binary frames, modify outgoing messages, or run mock device auto-responders in a sandboxed JavaScript engine with IntelliSense.

[See more →](/features/scripting)

</div>

![JavaScript Payload Decoder and Test Sandbox](/screenshots/scripts-decoder-sandbox.png)

</div>
</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Connections, TLS & Enhanced Auth

Connect over TCP or WebSocket using MQTT 5.0, 3.1.1, or 3.1.0. Supports SCRAM, Kerberos, OAuth2/JWT, mTLS certificate chains, broker TLS inspection, and OS key store secrets.

[See more →](/features/connections-security)

</div>

![MQTT 5.0 CONNACK capabilities](/screenshots/conn-connack.png)

</div>
<div class="rider-card">
<div>

### Publish, Subscribe & Packet Inspector

Edit JSON or XML payloads with formatting and MQTT 5.0 properties, inspect `PUBACK` and `SUBACK` responses, and capture raw wire packets with automatic credential masking.

[Publish & Subscribe →](/features/publish-subscribe) · [Packet Inspector →](/features/packet-inspector)

</div>

![Packet Inspector wire packets](/screenshots/packet-list-masking.png)

</div>
</div>
