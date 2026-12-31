---
title: Debugging Home Assistant & Zigbee2MQTT over MQTT
description: Practical walkthrough for inspecting Zigbee2MQTT, Tasmota, EMS-ESP, and Home Assistant MQTT discovery topics using Topic Explorer, color tags, and JSON previews.
ogImage: screenshots/te-tree-filter.png
---

# Debugging Home Assistant & Zigbee2MQTT over MQTT

When a Zigbee sensor stops updating, a Tasmota plug behaves strangely, or a Home Assistant MQTT discovery entity does not show up, looking straight at the broker traffic is usually the fastest way to see what is happening.

## 1. Connect to your Home Assistant broker

1. Open **Connect** and create a profile for your broker (usually port `1883` for TCP or `8883` for TLS).
2. Enter your MQTT username and password. Check **Save password in OS key store** so credentials stay out of plaintext files.
3. Click **Connect**.

## 2. Subscribe with color tags

On the **Subscribe** page, subscribe to `#` to see all traffic, and optionally add color-tagged subscriptions for your main integrations:

- `zigbee2mqtt/#` — Blue
- `tele/#` — Amber (Tasmota telemetry)
- `ems-esp/#` — Emerald (heating/thermostat data)

Messages in **Inflight** automatically get a colored accent bar on the left based on the most specific matching subscription.

![Color-tagged smart home messages in Inflight](/screenshots/inflight-color-list.png)

## 3. Browse devices in Topic Explorer

Switch to **Topic Explorer** to inspect the broker as a tree instead of a scrolling log:

- **Mute noisy branches:** Right-click folders like `homeassistant` (hundreds of retained discovery configs) and pick **Mute / Hide Subtree** so your active sensors stay in view.
- **Search by device or value:** Switch the filter to **Substring**, **Wildcard** (e.g. `zigbee2mqtt/+/availability`), or turn on **Payload** to search inside JSON values.
- **Check live updates:** Leave change highlighting on to spot which devices publish most often and check inter-message delays in the history table.

![Topic Explorer showing smart-home telemetry](/screenshots/te-tree-filter.png)

## 4. Test commands without touching automations

Select any device topic in Topic Explorer and click **Publish** (Quick Publish), or click **Repeat** on a previous message. Adjust the JSON payload in the syntax-highlighted editor (for example sending `{"state": "ON"}` to `zigbee2mqtt/<device>/set`) and watch the response arrive in real time.

## 5. Compare telemetry changes & plot live power charts

- **Spot real state changes:** Click **Diff** on a Zigbee2MQTT device topic in Topic Explorer and click **`+ Common volatile`** (or ignore `last_seen`) to hide repeating timestamps and highlight only real changes such as `power`, `current`, or `update.state`.
- **Plot live sensors:** Click **Plot** on a smart plug or power meter topic (such as `zigbee2mqtt/office_socket_pc`), pick `$.power` and `$.current` or overlay multiple devices on `Y1` / `Y2` in [Live Payload Charts](/features/payload-charts), and click any spike on the chart to inspect its full JSON payload and MQTT 5.0 User Properties.

## Related Features

- [Topic Explorer](/features/topic-explorer)
- [Live Payload Charts](/features/payload-charts)
- [Payload Diff View](/features/payload-diff)
- [Inflight Messages & Filters](/features/inflight)
- [Safely Deleting Retained MQTT Messages](/guides/clean-retained-messages)
