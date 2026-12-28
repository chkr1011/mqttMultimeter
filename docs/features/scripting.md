---
title: MQTT JavaScript Scripting, Binary Decoders & Mock Devices
description: Automate MQTT workflows, decode custom binary payloads, transform outgoing messages, or run mock device auto-responders in a sandboxed JavaScript runtime with IntelliSense.
ogImage: screenshots/scripts-decoder-sandbox.png
---

# JavaScript Scripting & Automation

mqttMultimeter includes a sandboxed JavaScript runtime (powered by Jint) with no arbitrary access to your OS or .NET runtime. Use it to automate tests, decode binary payloads, transform outgoing messages, or mock MQTT devices.

<div class="rider-wide">

### Four script modes and an offline Test Sandbox

Pick a mode for each script from the config bar:

- **Workflow (`WORKFLOW`):** Run manually with top-level `await` to connect, subscribe, publish, wait for replies, and assert payloads.
- **Payload Decoder (`DECODER`):** Decode binary or proprietary payloads into formatted JSON or text right inside the Payload Inspector (`Auto` or `Script: <Name>`).
- **Publish Pre-Processor (`PRE-PUBLISH`):** Inject sequence numbers, timestamps, or headers into outgoing `message` objects — or return `false` to cancel a publish.
- **Auto-Responder (`RESPONDER`):** Listen on a topic filter and send automatic replies to simulate hardware devices. Built-in queue, rate limits (50 triggers/s), and a 1.5 s self-echo guard prevent feedback loops.

Switch to **Test Sandbox & Output** to test decoders, pre-processors, and auto-responders offline against sample Text/JSON or HEX payloads before enabling them on live traffic.

![Binary Payload Decoder and Test Sandbox](/screenshots/scripts-decoder-sandbox.png)

</div>

<div class="rider-wide">

### IntelliSense, API Reference, and starter templates

Press `Ctrl+Space` (or type `.`) for context-aware autocompletion of `client`, `message`, `state`, `console`, and live names of your saved Connection, Publish, and Subscription profiles.

Toggle **API Reference** on the right for searchable snippets with one-click insert. Click **Templates** in the toolbar to start from five built-in examples:

1. Request / Response Smoke Test (`Workflow`)
2. Binary Environmental Sensor (`PayloadDecoder`)
3. Sequence & Timestamp Enricher (`PublishPreProcessor`)
4. Stateful Smart Switch Mock Device (`AutoResponder`)
5. Periodic Sensor Simulator (`Workflow`)

![Workflow script and collapsible API Reference](/screenshots/scripts-workflow-api.png)

</div>

## Scripting API Summary

| Object | Highlights |
|---|---|
| `client` | `connect(name?)`, `disconnect()`, `publish(topic, payload, opts?)`, `publishItem(name, overrides?)`, `subscribe(filter, qos?)`, `subscribeItem(name)`, `unsubscribe(filter)`, `waitForMessage(filterOrOpts, timeoutMs?)`, `delay(ms)`, `connections()`, `publishItems()`, `subscriptionItems()` |
| `message` | `topic`, `payload`, `bytes` (`Uint8Array`), `json()`, `text()`, `hex`, `base64`, `qos`, `retain`, `contentType`, `responseTopic`, `correlationData`, `userProperties` |
| `state` | Shared in-memory session store across script runs: `get`, `set`, `increment`, `remove`, `has`, `keys`, `clear` (plus a **Reset State** button in the sidebar) |
| `console` | `log`, `info`, `warn`, `error`, `debug` (printed to the Console tab) |

### Sandbox Limits

Scripts run under strict resource limits: **5 s** hook timeout (**5 min** for manual workflows), **64 MiB** memory cap, **128** max recursion depth, and bounded statement budgets.
