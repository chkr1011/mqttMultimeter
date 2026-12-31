---
title: MQTT Payload Diff View — Semantic JSON, Side-by-Side & Binary HEX Diff
description: Compare consecutive MQTT messages, pin a fixed baseline, ignore volatile JSON fields like timestamp or last_seen, and inspect byte-level HEX diffs in Topic Explorer and Inflight.
ogImage: screenshots/diff-side-by-side.png
---

# Payload Diff View

Telemetry and device state payloads often repeat dozens of unchanged fields while only one or two properties actually change. The built-in **Payload Diff View** in [Topic Explorer](/features/topic-explorer) and [Inflight](/features/inflight) lets you compare messages asynchronously without freezing the UI.

<div class="rider-wide">

### Side-by-Side, Unified, and Baseline Pinning

Open the diff view with a single click on the **Diff** button in the Topic Explorer or Inflight message header:

- **Instant consecutive comparison:** In Topic Explorer, enabling **Diff** compares the selected message against its immediate predecessor (automatically jumping to the latest two messages if message `#1` was selected). In Inflight, **Diff** compares against the previous message on the same topic.
- **Baseline Pinning:** Right-click any historical message and choose **Pin as Diff Baseline (Left)** to lock it as a fixed reference while selecting or receiving newer messages on the right — ideal for spotting cumulative state drift over time.
- **Arbitrary two-message comparison:** Pin any message in Inflight or Topic Explorer and compare it with any other message (even across different topics), swap sides with one click, step through changes with next/previous hunk buttons, or copy the formatted diff to the clipboard.

![Side-by-Side Payload Diff showing pinned baseline, inline changes, and ignored volatile field](/screenshots/diff-side-by-side.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Semantic JSON Delta & persisted ignored fields

Switch to **JSON Changes** to focus purely on added, removed, and modified keys — ignoring whitespace and key-order differences — complete with automatic numeric delta badges (for example `+118 (+52.7%)`).

Volatile fields such as `timestamp`, `ts`, `uptime`, `seq`, or `last_seen` can be ignored with a single click on **Ignore** next to any changed row or via the **`+ Common volatile`** button. Ignored fields are shared across Topic Explorer and Inflight and persisted across app restarts.

</div>

![Semantic JSON Changes view with numeric delta badges and ignored fields](/screenshots/diff-semantic-json.png)

</div>
<div class="rider-card">
<div>

### Multi-format decoding & Binary HEX diff

Payload Diff works across formatted text and binary payloads alike:

- **Format-aware diffing:** Automatically detects JSON, XML, UTF-8 text, MessagePack, Sparkplug B, and optional Base64 unwrapping (or lets you pick any decoder manually).
- **Binary / HEX mode:** Non-text binary payloads automatically open in byte-level **HEX** diff mode, highlighting changed byte offsets, length deltas, and side-by-side ASCII.
- **Collapse unchanged lines:** Toggle **Collapse unchanged** to fold large identical sections and expand individual hunks on demand.

</div>
</div>
</div>

## Related Features

- [Topic Explorer](/features/topic-explorer)
- [Inflight Messages & Filters](/features/inflight)
- [Live Payload Charts](/features/payload-charts)
- [Payload Previews & Hex Inspector](/features/payload-inspection)
