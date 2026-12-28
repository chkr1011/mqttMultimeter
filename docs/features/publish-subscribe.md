---
title: MQTT Publish & Subscribe — JSON Editor, Color Tags & MQTT 5.0
description: Save reusable MQTT publish items and subscriptions with JSON/XML syntax highlighting, MQTT 5.0 properties, subscription color tags, and full PUBACK/SUBACK inspection.
ogImage: screenshots/publish-json-editor.png
---

# Publish & Subscribe

Save reusable publish payloads and subscription filters so you do not have to retype topics and options between sessions.

<div class="rider-wide">

### Payload editor and MQTT 5.0 publish options

Switch between **Text**, **JSON**, **XML**, **Base64**, and **Path** (reads raw bytes from a local file). JSON and XML modes provide syntax highlighting, one-click reformatting, word wrap, font zoom, and load/save buttons.

Under **Properties** and **User Properties**, set QoS (`0`, `1`, `2`), **Retain**, **Content type**, **Payload format**, **Message expiry interval**, **Topic alias**, **Subscription identifier**, **Response topic**, and custom MQTT 5.0 user properties.

After publishing, the **Response** panel shows the broker's `PUBACK` / `PUBCOMP` status, reason code, packet ID, and response user properties. You can also jump here via **Quick Publish** or **Repeat** from Topic Explorer and Inflight.

![Publish JSON BufferEditor](/screenshots/publish-json-editor.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Subscription options and color tags

Configure QoS, **Retain handling** (`0`, `1`, `2`), **No local**, **Retain as published**, and MQTT 5.0 user properties per subscription profile.

Pick one of 8 preset colors (or enter a custom hex color) to tag matching messages on the [Inflight](/features/inflight) page.

</div>

![Subscription options and color tag palette](/screenshots/subscribe-options-tags.png)

</div>
<div class="rider-card">
<div>

### Color-coded list and SUBACK details

Saved subscriptions display their color bar directly in the sidebar. Subscribe or unsubscribe at any time and inspect the broker's `SUBACK` / `UNSUBACK` granted QoS, reason code, reason string, and packet identifier below.

</div>

![SUBACK response card](/screenshots/subscribe-suback.png)

</div>
</div>
