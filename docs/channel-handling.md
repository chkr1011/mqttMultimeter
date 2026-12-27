# Channel handling

This app uses a three-stage pipeline per connection:

1. **Channels** (ingestion + backpressure): buffer raw events from MQTTnet callbacks.
2. **Reactive streams** (distribution): `Subject<T>` → hot `IObservable<T>` for multicasting.
3. **Subscriber pipelines** (transformation + batched UI): `.Select(Map)` → `.Buffer(N ms)` → `.ObserveOn(UI)` → `SourceList.Edit()`.

Both the message channel and the packet inspection channel use a bounded
50,000-item channel with fixed internal pipeline parameters (200 ms UI batching
window, 200 ms status-bar counter refresh). Two high-level options can be
configured and persisted per connection under **Message Processing**:

- **Max UI items** (default `50,000`, range `1,000`–`100,000`)
- **Drop messages on overload** (default enabled)

**Important:** The packet inspection channel always uses `DropOldest` and
non-blocking writes internally, regardless of the connection's overload setting.
See [Packet inspection and keep-alive](#packet-inspection-and-keep-alive) for details.

## Why channels

MQTT traffic can arrive much faster than the UI thread can process it. Channels provide
a buffer between the MQTT client callbacks and the UI handlers so the app can smooth
bursts, apply backpressure or drops, and keep the UI responsive. If you want more detail
on these concepts, see:

- Backpressure: https://en.wikipedia.org/wiki/Backpressure
- Bounded buffers: https://en.wikipedia.org/wiki/Buffer_(computer_science)
- Producer-consumer: https://en.wikipedia.org/wiki/Producer%E2%80%93consumer_problem

For high-throughput scenarios (8K+ messages/second), see the dedicated
[High-throughput guide](high-throughput-guide.md).

## Bounded channels and overload behavior

Both channels are always **bounded** with a capacity of **50,000 items**. In .NET,
`BoundedChannel<T>` grows its internal buffer on demand rather than pre-allocating
all slots up front, so normal low-traffic sessions incur no extra memory overhead
while unexpected traffic bursts (such as subscribing to `#` on a busy broker) are
safely capped against out-of-memory conditions.

Each connection can choose how the message channel reacts if all 50,000 slots fill up
via **Drop messages on overload** (persisted per server):

### Drop messages on overload enabled (`DropOldest`, default)

Drops the oldest queued item when the channel is full and keeps the newest data.

Pros
- Bounds channel memory when the consumer thread falls behind the incoming rate.
- Keeps the most recent messages when the channel overflows.
- Keeps `AutoAcknowledge = true` so dropped QoS 1/2 messages are never left
  unacknowledged at the broker.

Cons
- Older queued messages are lost if arrival rate exceeds consumer throughput.
- Does **not** throttle UI-thread rendering load: if the consumer drains the channel
  faster than the UI thread can render batches, items queue downstream in Rx and no
  channel drops occur. Lower **Max UI items** to reduce UI-thread load.

Use when
- Monitoring busy brokers or wildcard (`#`) subscriptions where freshness and bounded
  channel memory matter most.

### Drop messages on overload disabled (`Wait` / backpressure)

The producer waits until a channel slot becomes free, and `AutoAcknowledge` is set
to `false` so `PUBACK`/`PUBREC` is only sent once the consumer drains the message.

Pros
- Lossless channel ingestion; preserves ordering.
- Applies MQTT flow control for **QoS 1/2** via deferred acknowledgments and `ReceiveMaximum`.

Cons
- Can slow down incoming QoS 1/2 delivery under heavy consumer load.
- For **QoS 0**, waiting does not slow down the broker (there are no QoS 0
  acknowledgments); MQTTnet continues buffering incoming packets internally.

Use when
- Lossless channel ingestion is required for QoS 1/2 workloads.

## Observability

Use the status bar counters to monitor:

- Received: total messages received in the session.
- Notified: messages delivered to handlers.
- Buffered: messages currently queued.
- Dropped: messages discarded when **Drop messages on overload** is enabled.

Counters are refreshed via a `DispatcherTimer` on the UI thread every **200 ms**.
This is fast enough for visual feedback while avoiding unnecessary UI thread wake-ups.
The timer is created on connect and stopped/disposed on disconnect.

If the UI feels sluggish on a high-traffic server, lower **Max UI items** for that
connection (or pause Topic Explorer recording during extreme bursts).

### Drops in the application log

Drops are not logged one by one: under load that would be thousands of entries per
second. `DropReporter` counts them and logs one warning per second for dropped
messages, one for dropped packet inspections and one for messages skipped by the rate
limit of the auto-responder scripts, each with the number of drops since the previous
one. A second without drops logs nothing. Disconnecting logs what is still unreported.

## Packet inspection and keep-alive

The packet inspection channel behaves differently from the message channel to protect
connection stability.

### Why packet inspection never blocks

The MQTT client library processes all packets—including keep-alive (PINGREQ/PINGRESP)—on
an internal thread. The packet inspector callback runs on this same thread. If that
callback blocks (for example, waiting for a full bounded channel), keep-alive packets
cannot be sent or received. The broker will then time out the connection, typically
after the configured keep-alive interval (often 10–30 seconds).

Symptoms of this issue in the log:
- "Communication error while receiving packets"
- "Communication error while sending/receiving keep alive packets"
- "Disconnecting [Timeout=00:00:10]"

### How the app handles this

To prevent accidental disconnections:

1. **Handler always registered before connect.** The `InspectPacketAsync` handler is
   registered before `ConnectAsync()` is called, not dynamically after connection.
   
   **Why?** MQTTnet's `InspectPacketAsync` event is not safe to subscribe/unsubscribe
   while the client is connected and processing packets. Adding or removing handlers
   during the receive loop causes race conditions that lead to disconnections.

2. **Flag-based enable/disable.** Instead of subscribing/unsubscribing from the event,
   the handler checks `_isInspectingPackets` flag and returns immediately if disabled.
   This has minimal overhead (just a boolean check).

3. **Non-blocking writes.** The handler uses `TryWrite`, which never blocks. If the
   channel is full, the packet is simply dropped.

4. **Drops are counted.** When packet enqueueing fails due to overload, the drop is
    counted and reported in the summary described under
    [Drops in the application log](#drops-in-the-application-log). Note that the status
    bar **Dropped** counter tracks message-channel drops; packet-inspection drops are not
    included in that counter.

### Keep-alive with a busy broker

MQTTnet closes the connection when a ping is not answered within half of the keep-alive
interval. A broker that sends a lot of data, for example after a subscription to `#`, can
answer later than that while messages still arrive.

`MqttClientService.KeepConnectionAliveAsync` avoids this. It sends a ping every quarter of
the interval as long as complete packets arrive, including the answers to earlier pings. An
unanswered ping does not close the connection. When nothing arrives anymore, it stops, and
the keep-alive of MQTTnet detects the dead connection. The packet inspector shows these pings.

### MQTTnet source code analysis

The race condition occurs in the following MQTTnet code paths:

**1. `AsyncEvent<T>.AddHandler()` in `MQTTnet/Internal/AsyncEvent.cs`:**
```csharp
public void AddHandler(Func<TEventArgs, Task> handler)
{
    lock (_handlers)
    {
        _handlers.Add(new AsyncEventInvocator<TEventArgs>(null, handler));
        HasHandlers = true;
        _handlersForInvoke = new List<AsyncEventInvocator<TEventArgs>>(_handlers);  // Creates NEW list
    }
}
```

**2. `MqttPacketInspector.InspectPacket()` in `MQTTnet/Diagnostics/PacketInspection/MqttPacketInspector.cs`:**
```csharp
async Task InspectPacket(byte[] buffer, MqttPacketFlowDirection direction)
{
    var eventArgs = new InspectMqttPacketEventArgs(direction, buffer);
    await _asyncEvent.InvokeAsync(eventArgs).ConfigureAwait(false);  // Called on receive loop
}
```

**3. `AsyncEvent<T>.InvokeAsync()` in `MQTTnet/Internal/AsyncEvent.cs`:**
```csharp
public async Task InvokeAsync(TEventArgs eventArgs)
{
    var handlers = _handlersForInvoke;  // Gets reference
    foreach (var handler in handlers)   // Iterates
    {
        await handler.InvokeAsync(eventArgs).ConfigureAwait(false);
    }
}
```

**The race window:**
1. Receive loop calls `InvokeAsync()`, gets `_handlersForInvoke` reference
2. User calls `AddHandler()` on another thread, replaces `_handlersForInvoke` with new list
3. The iteration behavior becomes undefined
4. Socket operations may fail, keep-alive times out, connection drops

### Trade-off

We accept the small overhead of always having the `InspectPacketAsync` handler
registered in exchange for:
- Stable connections without risk of disconnections
- Ability to toggle inspection on/off at any time
- No race conditions during enable/disable

The overhead when inspection is disabled is minimal: just a boolean check that
returns `Task.CompletedTask` immediately.

### Recommendations for packet inspection

- The packet inspection channel is fixed at 50,000 items with `DropOldest` and
  non-blocking `TryWrite`.
- Under extreme load, oldest packets are dropped to keep the connection alive.
- Packet inspection never uses `Wait` mode because blocking the MQTT receive loop
  would starve keep-alive packets and disconnect the client.

## Thread safety and counters

The status bar counters (Received, Notified, Buffered, Dropped) are updated from
background threads and read from the UI thread.

### Why plain reads and writes are sufficient

Each counter has exactly one writer thread. The app starts two dedicated
`Task.Factory.StartNew(..., TaskCreationOptions.LongRunning)` consumer tasks per
connection — one for the message channel, one for the packet inspection channel.
Each task runs a loop that reads from its channel and calls `Subject<T>.OnNext()`
to push events into the reactive stream. Because each consumer task is a single
long-running thread, the counter increments within that task (`_notifiedMessagesCount++`)
are always single-writer.

| Counter | Writer thread | Where |
|---------|---------------|-------|
| Received | MQTTnet receive loop (single internal thread) | `OnApplicationMessageReceived` |
| Enqueued | MQTTnet receive loop (same thread as Received) | `OnApplicationMessageReceived`, after channel write |
| Notified | Message consumer task (`ConsumeReceivedMessagesAsync`, `LongRunning`) | After `_messageSubject.OnNext()` |
| Dropped | Channel drop callback (invoked on the writer's thread — the MQTTnet receive loop) | `OnMessageDropped` |

The packet inspection consumer task (`ConsumePacketInspectionsAsync`, also `LongRunning`)
follows the same single-writer pattern for its own processing.

With a single writer per counter, plain `counter++` and reads are safe because:

1. **No concurrent writes**: Since only one thread modifies each counter, there's
   no risk of lost updates from interleaved read-modify-write operations.

2. **64-bit atomicity**: On 64-bit systems (the common case), reads and writes of
   `long` values are atomic at the hardware level — no "torn reads."

3. **Eventual visibility**: CPU cache coherence protocols (like MESI) ensure that
   updates eventually become visible to other cores. The UI polls counters on a
   timer (every 200ms), so brief staleness is imperceptible.

4. **Display-only purpose**: These counters are informational. Millisecond-level
   staleness doesn't affect correctness — users cannot perceive such delays.

### Consumer tasks and Subject.OnNext()

Each consumer task's loop looks like:

```csharp
// ConsumeReceivedMessagesAsync — runs on a dedicated LongRunning thread
while (await reader.WaitToReadAsync(ct).ConfigureAwait(false))
{
    while (reader.TryRead(out var eventArgs))
    {
        _notifiedMessagesCount++;
        _messageSubject?.OnNext(eventArgs);  // single-writer: only this task calls OnNext

        if (!eventArgs.AutoAcknowledge)
        {
            await eventArgs.AcknowledgeAsync(ct).ConfigureAwait(false);
        }
    }
}
```

`Subject<T>.OnNext()` is called from exactly one thread. This matters because:
- The downstream `.Select(Map)` runs on this same thread (no scheduler switch yet).
- `Buffer(TimeSpan)` internally uses a timer, but the event delivery is serialized.
- Only after `.ObserveOn(RxApp.MainThreadScheduler)` does work move to the UI thread.

### When would you need Volatile or Interlocked?

- **`Volatile`**: Use when you need guaranteed immediate visibility across threads,
  or when targeting 32-bit systems where `long` reads could tear.

- **`Interlocked`**: Use when multiple threads may increment the same counter
  concurrently, because `counter++` is three operations that could interleave.
  `DropReporter` uses it for its own counters: the MQTT threads increment them while
  a timer thread reads and resets them.

## DynamicData SourceList for UI collections

For high-throughput scenarios, the app uses `SourceList<T>` from the DynamicData
library instead of plain `ObservableCollection<T>`.

### Why SourceList?

`ObservableCollection<T>` has limitations:
- Must be modified on the UI thread
- Each `Add()` triggers an immediate `CollectionChanged` event
- No built-in batching or throttling

`SourceList<T>` from DynamicData provides:
- Thread-safe modifications from any thread
- Change sets that batch multiple operations
- Reactive pipeline with filtering, sorting, throttling
- Automatic UI thread marshalling via `ObserveOn()`

### Critical: Add() vs Edit()

`SourceList.Add()` is a convenience method that internally calls
`source.Edit(list => list.Add(item))` — each call emits a **separate**
`IChangeSet<T>`. In a loop of 50 items, this means 50 changesets →
50 `Bind()` updates → 50 `CollectionChanged` events → potentially 50
layout/render passes.

**Always use `Edit()` when inserting multiple items:**

```csharp
// BAD: 50 items → 50 changesets → 50 UI updates
foreach (var item in batch)
    _source.Add(item);           // Each Add = Edit(list => list.Add(item))

// GOOD: 50 items → 1 changeset → 1 UI update
_source.Edit(list =>
{
    foreach (var item in batch)
    {
        list.Add(item);
        if (list.Count > 1000) list.RemoveAt(0);
    }
});
```

From DynamicData source (`SourceListEditConvenienceEx.cs`):
```csharp
public static void Add<T>(this ISourceList<T> source, T item)
{
    source.Edit(list => list.Add(item));  // Each call = separate changeset!
}
```

The `Edit()` method uses an internal `_editLevel` counter. Changes accumulate
while `_editLevel > 0` and only emit a single `IChangeSet` when the outermost
`Edit()` completes.

### Usage pattern

```csharp
// Field: thread-safe source list
readonly SourceList<ItemViewModel> _itemsSource = new();
readonly ReadOnlyObservableCollection<ItemViewModel> _items;

// Constructor: set up the reactive pipeline
_itemsSource.Connect()
    .Filter(filter)
    .Sort(SortExpressionComparer<ItemViewModel>.Ascending(t => t.Number))
    .ObserveOn(RxApp.MainThreadScheduler)  // Marshal to UI thread
    .Bind(out _items)                       // Bind to ReadOnlyObservableCollection
    .Subscribe();

// Insert a batch — always use Edit()
_itemsSource.Edit(list =>
{
    foreach (var vm in batch)
    {
        list.Add(vm);
        if (list.Count > 1000) list.RemoveAt(0);
    }
});
```

### Benefits for high throughput

1. **No dispatcher flooding**: `Edit()` batches all changes into one `IChangeSet`.
2. **Thread-safe adds**: Background threads can add items without `Dispatcher.Post`.
3. **Built-in operators**: Use `.Filter()`, `.Sort()`, `.Throttle()` in the pipeline.
4. **Automatic cleanup**: `ObserveOn()` handles all UI thread marshalling.

### When to use each collection type

| Type | Use case |
|------|----------|
| `ObservableCollection<T>` | Low-throughput, UI-thread only modifications |
| `SourceList<T>` | High-throughput, multi-threaded modifications |
| `SourceCache<T,K>` | Keyed data with updates by key |

## Reactive stream pipeline

After channels decouple ingestion from processing, **reactive streams** handle
distribution and transformation.

### Architecture overview

```
MQTTnet callback
    → Channel<T> (backpressure/drops)
        → Consumer task (LongRunning, single thread)
            → Subject<T>.OnNext()
                → IObservable<T> (hot, Publish().RefCount())
                    → Subscriber pipeline:
                        .Select(Map)           ← transform on stream thread
                        .Buffer(200ms)         ← collect mapped items
                        .Where(batch.Count>0)  ← skip empty batches
                        .ObserveOn(UI)         ← marshal to UI thread
                        .Subscribe(batch =>    ← SourceList.Edit() bulk insert)

    Topic Explorer variant:
        .Select(unwrap)                        ← unwrap eventArgs (stream thread)
        .Buffer(200ms)                         ← collect messages
        .Where(batch.Count>0)                  ← skip empty batches
        .Select(PrepareBatchInserts)           ← tree walk + node creation (stream thread)
        .ObserveOn(UI)                         ← marshal to UI thread
        .Subscribe(FlushBatchInserts)          ← Edit() + AddMessage (UI thread)
```

### Session lifecycle

On **Connect**:
1. `StartChannelProcessing()` creates channels + consumer tasks and starts the `DropReporter`.
2. `StartReactiveStreams()` creates `Subject<T>` + `Publish().RefCount()` observables.
3. Session events (`MessageStreamConnected`, etc.) fire, passing the `IObservable<T>`.
4. Each subscriber builds its pipeline and stores the subscription in a `CompositeDisposable`.

On **Disconnect**:
1. `StopReactiveStreams()` calls `OnCompleted()` + `Dispose()` on subjects.
2. Session events (`MessageStreamDisconnected`, etc.) fire.
3. Each subscriber disposes its `CompositeDisposable`.
4. `StopChannelProcessingAsync()` cancels consumer tasks, completes channels and stops
   the `DropReporter`, which logs the drops not reported yet.

### Why .Select() before .Buffer()

The `.Select()` operator runs **on the stream thread** (the consumer task thread),
not on the UI thread. This moves ViewModel creation off the UI thread:

```csharp
stream
    .Select(MapPacket)                      // ← runs on consumer task thread
    .Buffer(TimeSpan.FromMilliseconds(200)) // ← collects already-mapped VMs
    .Where(batch => batch.Count > 0)
    .ObserveOn(RxApp.MainThreadScheduler)   // ← only the insert hits the UI thread
    .Subscribe(batch => InsertBatch(batch));
```

**Before** (transform on UI thread):
```
stream → Buffer(raw events) → ObserveOn(UI) → foreach: create VM + Add() ← UI thread does ALL work
```

**After** (transform on stream thread):
```
stream → Select(create VM) → Buffer(VMs) → ObserveOn(UI) → Edit(bulk insert) ← UI thread only inserts
```

**Topic Explorer** (two-phase offload):
```
stream → Select(unwrap) → Buffer(msgs) → Select(PrepareBatchInserts) → ObserveOn(UI) → FlushBatchInserts
                                                ↑ stream thread                            ↑ UI thread
                                           tree walk + node creation               Edit() + AddMessage
```

This matters because ViewModel creation can involve:
- String formatting (timestamps, hex encoding)
- Object allocation (closures, event handlers)
- Property initialization

None of this needs the UI thread. Only the `SourceList.Edit()` bulk insert
(which updates the bound collection) must run on the UI thread.

### Per-subscriber pipelines

| Subscriber | `.Select()` maps | Buffer | UI work |
|------------|-------------------|--------|---------|
| Inflight | `EventArgs` → `InflightPageItemViewModel` | 200 ms | `SourceList.AddRangeAndTrim()` via `Edit()` |
| Packet Inspector | `InspectMqttPacketEventArgs` → `PacketViewModel` | 200 ms | `SourceList.AddRangeAndTrim()` via `Edit()` |
| Log | `MqttNetLogMessagePublishedEventArgs` → `LogItemViewModel` | 200 ms | `SourceList.AddRangeAndTrim()` via `Edit()` |
| Topic Explorer | `EventArgs` → `MqttApplicationMessage` (unwrap) → `PrepareBatchInserts` (tree walk + node creation) | 200 ms | `FlushBatchInserts`: `Edit()` per SourceList + `AddMessage()` |

A fixed 200 ms buffer window caps UI updates at ~5 batches/second under heavy load,
keeping UI-thread load significantly lower than shorter windows (such as 50–100 ms)
at 50,000 UI items while staying responsive for live monitoring.

### Topic Explorer two-phase offload

Unlike the other subscribers that create a single ViewModel per message,
the Topic Explorer must walk a hierarchical tree, create intermediate
nodes, and maintain a lookup dictionary. This work is now split across
two threads:

| Phase | Thread | Work |
|-------|--------|------|
| `PrepareBatchInserts` | Stream thread | `string.Split('/')`, `ConcurrentDictionary` lookups, `TopicExplorerTreeNodeViewModel` creation, staging `SourceList` adds into a `pendingAdds` dictionary |
| `FlushBatchInserts` | UI thread | `sourceList.Edit(inner => inner.AddRange(newNodes))` per SourceList, `node.AddMessage()` / `node.Clear()` |

This means the UI thread only performs the minimal SourceList mutations
and message data application — all tree traversal and allocation runs
on the consumer task thread.

