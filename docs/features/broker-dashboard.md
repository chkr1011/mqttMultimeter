---
title: MQTT $SYS Broker Dashboard & Live Traffic Profiler
description: Monitor Mosquitto and MQTT broker $SYS metrics with sparklines and detachable charts, or profile live inbound/outbound message rates, rate spikes, and top topics on any broker.
ogImage: screenshots/dash-sys-kpis.png
---

# Broker Dashboard & Traffic Profiler

Watch broker telemetry in **Broker Dashboard (`$SYS`)** and analyze real-time client message rates in the dedicated **Live Traffic Profiler** view.

<div class="rider-wide">

### `$SYS` broker KPI cards and sparklines

Click the subscribe button in the toolbar to subscribe to `$SYS/#`. Turn on **Isolate `$SYS/#`** to keep system telemetry out of Inflight and Topic Explorer while watching the dashboard.

Eight KPI cards track connected clients, subscriptions, retained messages, broker heap/memory, message rates (`/min`), and byte rates (`/min`), along with three balance bars underneath. Empty cards can be hidden automatically if your broker does not publish every `$SYS` metric.

![Broker Dashboard $SYS KPI cards](/screenshots/dash-sys-kpis.png)

</div>

<div class="rider-grid">
<div class="rider-card">
<div>

### Zoomable detail charts and pop-out windows

Click any KPI card or double-click any numeric row in the `$SYS` table to open the detail chart. Hover to inspect exact timestamps and values; rate cards also draw a dashed 5-minute rolling average line.

Each detail view displays `Latest`, `Min`, `Avg`, `P95`, `Max`, and `Samples`. Click **Detach** to pop the chart out into a separate resizable window so you can watch it while working on other pages.

</div>

![Detail chart overlay](/screenshots/dash-detail-chart.png)

</div>
<div class="rider-card">
<div>

### Raw `$SYS` table and custom pinned cards

All received `$SYS` topics are listed below the cards with live values, update counters, timestamps, and inline sparklines for numeric payloads.

Filter the table by topic or value, or click the star icon on any numeric `$SYS` topic to pin it as a custom KPI card at the top.

</div>

![Raw $SYS topics table](/screenshots/dash-sys-table.png)

</div>
</div>

## Live Traffic Profiler

<div class="rider-wide">

### Real-time rates, anomalies, and traffic breakdown

Live Traffic Profiler runs on the traffic flowing through your client — even on brokers that do not expose `$SYS/#`. It tracks **Inbound Rate**, **Outbound Rate**, **Bandwidth**, **Active Topics**, and **Avg Payload**, plus distribution bars for direction, QoS, and retained vs. live messages.

A rolling spike detector flags sudden rate jumps (over 3× the baseline mean and 3σ above baseline) directly on the KPI cards and topic rows. The header strip also counts duplicate (`DUP`) deliveries, payloads over 64 KB, and topic smells (leading/trailing spaces or empty `//` segments).

![Live Traffic Profiler KPI cards](/screenshots/dash-traffic-kpis.png)

</div>

<div class="rider-wide">

### Top Topics Leaderboard

The leaderboard ranks your top 50 active topics by rate, message count, total bytes, and average payload size, with an inline activity sparkline for each row.

Double-click a topic to jump straight into **Topic Explorer**, or use the row action buttons to filter it in **Inflight** or open its rate chart.

![Top Topics Leaderboard](/screenshots/dash-traffic-leaderboard.png)

</div>
