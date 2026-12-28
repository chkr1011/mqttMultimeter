---
title: Monitoring Mosquitto $SYS Metrics & Finding Noisy Topics
description: How to monitor Mosquitto broker health with $SYS charts, pin custom metrics, and use Live Traffic Profiler to spot high-rate topics, large payloads, and rate spikes.
ogImage: screenshots/dash-sys-kpis.png
---

# Monitoring Mosquitto `$SYS` Metrics & Finding Noisy Topics

Mosquitto and several other MQTT brokers publish internal health counters under `$SYS/#`. Combined with client-side traffic profiling, you can spot misbehaving devices before they overload your broker.

## 1. Watch broker health via `$SYS/#`

1. Connect to your broker and open **Broker Dashboard (`$SYS`)**.
2. Click the subscribe button in the toolbar to subscribe to `$SYS/#`.
3. Leave **Isolate `$SYS/#`** enabled so system telemetry does not clutter Topic Explorer or Inflight.

Eight KPI cards display connected clients, subscriptions, retained messages, heap/memory usage, and 1/5/15-minute message and byte rates.

![Broker Dashboard $SYS KPI cards](/screenshots/dash-sys-kpis.png)

Click any KPI card to open a larger interactive chart with `Min`, `Avg`, `P95`, `Max`, and a dashed 5-minute rolling average. Use **Detach** to keep a chart open in a separate window while debugging elsewhere.

If your broker exposes additional numeric `$SYS` topics, click the star icon in the **All `$SYS` Topics** table to pin them as custom KPI cards.

## 2. Find noisy devices with Live Traffic Profiler

`$SYS` counters tell you overall broker load, not *which* topic is causing it. Subscribe to `#` (or a subtree) and open **Live Traffic Profiler**:

- Check **Inbound Rate**, **Outbound Rate**, **Bandwidth**, and **Avg Payload**.
- Watch the header strip for **Rate spikes**, **DUP** retransmissions, **Large (>64KB)** payloads, and **Topic smells** (stray spaces or empty `//` segments).
- Inspect the **Top Topics Leaderboard** to see which topics generate the highest message rate or byte volume.

![Top Topics Leaderboard](/screenshots/dash-traffic-leaderboard.png)

Double-click any topic in the leaderboard to jump straight to it in **Topic Explorer**, or use the row action buttons to filter it in **Inflight** or open its dedicated rate chart.

## Related Features

- [Broker Dashboard & Traffic Profiler](/features/broker-dashboard)
- [Inflight Messages](/features/inflight)
