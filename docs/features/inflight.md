---
title: MQTT Inflight Timeline, Filters & Request/Response Correlation
description: Inspect incoming and outgoing MQTT messages in one timeline with wildcard/regex/payload filtering, subscription color tags, MQTT 5.0 correlation linking, and .mqtt_inflight export.
ogImage: screenshots/inflight-color-list.png
---

# Inflight Messages

Inflight shows a live chronological stream of messages passing through your client. You can include both incoming messages and outgoing messages published from mqttMultimeter in the same timeline.

<div class="rider-wide">

### Multi-criteria filtering and saved presets

Filter messages by topic (**Substring**, **Wildcard** `+`/`#`, or **Regex**), traffic direction (**All**, **Received**, **Published**), retain state, or **Pinned** status.

Click **More** to expand the advanced filter row:

- **Payload search** with case-sensitive (`Aa`) and regex (`.*`) toggles
- **QoS toggles** (`0`, `1`, `2`)
- **MQTT 5.0 User Property** (`Key` = `Value`)
- **Time range** (`Last 1 min`, `5 min`, `15 min`, `1 hour`, or custom `HH:mm:ss` window)

Right-click any row to exclude a noisy topic or topic prefix from the current view, and use the bookmark button in the toolbar to save and reapply named filter presets.

![Inflight filter bar](/screenshots/inflight-filter-bar.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Subscription color tags and pinning

Subscriptions can carry a color tag (see [Publish & Subscribe](/features/publish-subscribe)). Matching messages display a colored accent bar on the left and a tag pill in the detail header, resolved by MQTT wildcard specificity (exact topic beats `+`, which beats `#`).

Pin important messages to keep track of them while scrolling. Auto-scroll pauses automatically as soon as you scroll up, and shows a **Jump to Latest** button until you return to the bottom.

</div>

![Color-tagged Inflight message list](/screenshots/inflight-color-list.png)

</div>
<div class="rider-card">
<div>

### MQTT 5.0 metadata and request/response correlation

Every message shows four tabs: **Payload**, **Properties**, **Correlation Data**, and **User Properties**.

When messages use MQTT 5.0 `CorrelationData` or `ResponseTopic`, mqttMultimeter links matching request and response rows automatically with a **Linked** badge and adds a **Jump to Response** / **Jump to Request** button to the header and context menu.

</div>

![Inflight message properties and metadata](/screenshots/inflight-properties.png)

</div>
</div>

## Export, Import, Diff, Plot, and Repeat

- **Payload Diff:** Click **Diff** in the message header (or right-click rows to pin a baseline) to compare payloads side by side or semantically in [Payload Diff View](/features/payload-diff).
- **Live Plotting:** Click **Plot** on any message to chart scalar values, auto-detected JSON fields, or custom JSONPath expressions in [Live Payload Charts](/features/payload-charts).
- **Export / Import (`.mqtt_inflight`):** Save captured messages to JSON and reload them later. Timestamps, direction, QoS, retain/dup flags, MQTT 5.0 properties, correlation data, user properties, and raw payload bytes are preserved.
- **Repeat:** Click **Repeat** on any message to open a pre-filled item on the [Publish](/features/publish-subscribe) page.
- **Delete Retained:** Send an empty retained payload to clear a retained message directly from the broker.
