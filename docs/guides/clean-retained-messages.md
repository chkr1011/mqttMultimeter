---
title: Safely Deleting Retained MQTT Messages (with Backup)
description: How to find stale retained MQTT messages, export a backup before removal, and clear single topics or entire subtrees recursively in mqttMultimeter.
ogImage: screenshots/te-history-preview.png
---

# Safely Deleting Retained MQTT Messages (with Backup)

Stale retained messages stay on the broker indefinitely — even after a device is removed or renamed. In MQTT, clearing a retained message means publishing a zero-length payload with `Retain = true` to the exact topic.

mqttMultimeter handles both single-topic cleanup and recursive subtree cleanup, with an optional backup export beforehand.

## Deleting a single retained topic

1. Subscribe to `#` (or the relevant branch) and open **Topic Explorer**.
2. Toggle the **Retained** filter chip in the filter bar so only topics with retained messages remain visible.
3. Select the topic and click **Delete Retained** in the detail header (or right-click the topic in the tree).

## Deleting an entire branch recursively

1. Right-click a folder in **Topic Explorer** and choose **Delete Retained Messages...** (or use the toolbar icon for the selected branch / full tree).
2. Review the list of affected retained topics, including payload previews and relative ages.
3. Optionally narrow the scope with the **age filter**:
   - `All retained`
   - `Older than 5 min`
   - `Older than 1 hour`
   - `Older than 24 hours`
   - `Older than 7 days`
4. Click **Export Backup Before Deleting** to save every affected retained message to a `.mqtt_inflight` / `.json` file.
5. Confirm deletion and watch the progress bar complete.

## Restoring from a backup

If you cleared a topic by mistake, import the saved `.mqtt_inflight` file on the **Inflight** page, select the message, and click **Repeat** to re-publish it with `Retain` enabled.

## Related Features

- [Topic Explorer](/features/topic-explorer)
- [Inflight Export & Import](/features/inflight)
