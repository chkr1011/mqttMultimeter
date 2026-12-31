---
title: MQTT Topic Explorer — Live Tree, Search & Retained Cleanup
description: Browse live MQTT topics in a tree, search with wildcards or regex, mute noisy branches, inspect message history, and delete retained messages recursively with backup export.
ogImage: screenshots/te-tree-filter.png
---

# Topic Explorer

Topic Explorer groups incoming messages into a live hierarchy based on topic segments. You can browse large brokers without getting lost in a flat log.

<div class="rider-split">

![Topic Explorer tree and filter bar](/screenshots/te-tree-filter.png)

<div>

### Live topic tree and search

Each branch shows its retained count, number of child topics, total messages, and time since the last update. Rows flash briefly when a new message arrives (toggleable in the toolbar).

Filter the tree by **Substring**, **MQTT Wildcard** (`+` and `#`), or **Regex**. Turn on **Payload** to match inside the latest message text, or **Retained** to show only retained topics.

Right-click any folder to mute a noisy subtree. Muted prefixes stay listed above the tree so you can restore them individually or all at once.

</div>
</div>

<div class="rider-split reverse">
<div>

### Message history and quick actions

Select a topic to see its message history on the right, including millisecond timestamps, retained flags, and inter-message delays.

Switch on **Track latest message** if you only care about the current value. From the topic header or context menu, you can open [Payload Diff](/features/payload-diff) (including baseline pinning), send fields straight to [Live Payload Charts](/features/payload-charts) via **Plot**, jump to **Publish** (Quick Publish), **Repeat** an earlier message, copy the topic path, or clear the retained message.

</div>

![Topic history and JSON preview](/screenshots/te-history-preview.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Recursive retained cleanup and backup

Right-click any branch or use the toolbar icon to delete retained messages recursively. You can narrow the list by age (older than 5 min, 1 hour, 24 hours, or 7 days).

Before deleting, click **Export Backup Before Deleting** to save every affected retained message to a `.mqtt_inflight` / `.json` file that can be re-imported later.

</div>
</div>
<div class="rider-card">
<div>

### Memory and history limits

High-volume brokers can generate thousands of topics quickly. Open the **Memory & History Limits** flyout in the toolbar to adjust:

- **Max messages per topic** (1 to 10,000, default `100`)
- **Max tracked topics** (0 for unlimited, up to 100,000, default `5,000`)

When the topic cap is reached, a banner warns you and offers a one-click `+5,000` bump.

</div>
</div>
</div>

<div class="rider-wide">

### Light and Dark theme

Topic Explorer and all other views support both Dark and Light themes. Switch anytime from **Settings** or the theme button in the bottom-right status bar.

![Topic Explorer in Light theme](/screenshots/te-light-theme.png)

</div>
