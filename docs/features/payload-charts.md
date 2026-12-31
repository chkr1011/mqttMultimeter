---
title: Live MQTT Payload Charts — Multi-Series Time-Series Plotting & JSONPath
description: Plot live numeric MQTT payloads, JSONPath fields, and boolean/discrete states on Dual-Y interactive time-series charts with zoom, pan, saved workspaces, color picker, message history inspection, and CSV/PNG export.
ogImage: screenshots/charts-main.png
---

# Live Payload Charts

The **Charts** workspace plots incoming numeric payloads, JSON properties, and boolean or discrete state values in real time. Organize multiple saved charts in a Master-Detail workspace, overlay metrics from different topics on Dual Y-Axes, and click any data point to inspect the underlying MQTT message and its User Properties.

<div class="rider-wide">

### Multi-chart workspace with Dual Y-Axes and live status

Create as many named charts as you need in the left sidebar. Each chart runs independently in the background, displays a red **LIVE** recording badge while connected (switching to **PAUSED** or **OFFLINE** automatically), and persists its series configuration across restarts.

- **Dual Y-Axes (`Y1` / `Y2`) & Normalize %:** Plot metrics with different magnitudes (such as whole-house watts vs. a single smart plug) on separate left/right Y-axes, or toggle **Normalize %** to compare curves on a shared 0–100% scale.
- **Curve modes & LTTB downsampling:** Switch per-series or chart-wide between **Linear**, **Stepped** (auto-selected for booleans and states like `ON`/`OFF`), and **Smooth** curves. A configurable ring-buffer sample cap (`500`–`10,000`) and LTTB downsampling keep memory flat during long sessions.
- **Interactive navigation:** Scroll to zoom X, `Ctrl`+scroll to zoom Y, drag to pan, double-click to reset zoom, and pause live redraws without losing incoming buffered samples.
- **Export:** Save visible series data to **CSV** or render a crisp high-DPI **PNG** snapshot.

![Live Payload Charts workspace plotting house power and PC socket power on Dual Y-Axes](/screenshots/charts-main.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Plot dialog with target chart selection and Json.NET JSONPath

Click **Plot** on any topic in [Topic Explorer](/features/topic-explorer) or [Inflight](/features/inflight) — or click **Fields…** directly in the Charts **Add Series** bar (with topic autocomplete from known topics):

- **Target chart selector:** Add new series to any existing chart or select **`+ Create new chart…`** to create and name a new chart inline.
- **Detected Properties tab:** Automatically discovers numeric, boolean, and discrete state fields (including nested JSON objects and arrays), lets you multi-select fields, and assign each one to `Y1 (L)` or `Y2 (R)`.
- **Custom JSONPath tab:** Write any Json.NET JSONPath expression (for example `$.sensors.temp`, `$.items[0].value`, `$.devices[?(@.id=='pump1')].power`, or `$..power`) with live match evaluation against the formatted payload preview.

</div>

![Plot Payload dialog with Target Chart selector and detected JSON properties](/screenshots/charts-plot-dialog.png)

</div>
<div class="rider-card">
<div>

### Series color picker, in-place editing, and mismatch feedback

Every series card below the chart gives you fast control without losing recorded samples:

- **Color Picker flyout:** Click the color swatch on any series to pick from 16 curated palette swatches, fine-tune with synchronized **Hue**, **Saturation**, and **Lightness** sliders, or type a custom `#RGB` / `#RRGGBB` hex code.
- **Edit Series flyout:** Rename a series label without losing buffered points, or edit its JSONPath with live preview — changing the JSONPath immediately re-evaluates all recorded messages in the chart.
- **Unmatched JSONPath indicator:** If messages arrive on a series' topic without matching its JSONPath or expected value type, an amber **`N unmatched`** badge highlights the mismatch immediately.

</div>
</div>
</div>

<div class="rider-wide">

### Synchronized Message History & MQTT 5.0 User Properties

Toggle **Messages** in the chart toolbar (or click any data point directly on the chart) to open a 50/50 split **Message History & Details** pane on the right:

- **Bidirectional sync:** Clicking a data point jumps to the exact underlying MQTT message on the right; selecting any message row draws a vertical highlight marker and ring on the corresponding point in the chart.
- **Full message inspector:** Inspect the complete **Payload**, **Properties**, **Correlation Data**, and **MQTT 5.0 User Properties** for every recorded data point, filter by topic on multi-topic charts, or **Repeat** / **Delete Retained** right from the header.

![Charts workspace with synchronized Message History and MQTT 5.0 payload and User Properties details](/screenshots/charts-messages-inspect.png)

</div>

## Related Features

- [Topic Explorer](/features/topic-explorer)
- [Inflight Messages & Filters](/features/inflight)
- [Payload Diff View](/features/payload-diff)
- [Debugging Home Assistant & Zigbee2MQTT over MQTT](/guides/home-assistant-zigbee2mqtt)
