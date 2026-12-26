using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Completion;

public sealed record ScriptApiEntry(
    string Category,
    string OwnerObject,
    string MemberName,
    string Badge,
    string Signature,
    string InsertText,
    int CursorOffsetFromEnd,
    string SnippetToInsert,
    string SummaryMarkdown,
    ScriptHookType[] SupportedHooks)
{
    public bool Supports(ScriptHookType hookType) => SupportedHooks.Contains(hookType);
}

public static class ScriptApiCatalog
{
    static readonly ScriptHookType[] AllHooks =
    [
        ScriptHookType.Workflow,
        ScriptHookType.PayloadDecoder,
        ScriptHookType.PublishPreProcessor,
        ScriptHookType.AutoResponder
    ];

    static readonly ScriptHookType[] ClientHooks =
    [
        ScriptHookType.Workflow,
        ScriptHookType.AutoResponder
    ];

    static readonly ScriptHookType[] MessageHooks =
    [
        ScriptHookType.PayloadDecoder,
        ScriptHookType.PublishPreProcessor,
        ScriptHookType.AutoResponder
    ];

    static readonly ScriptHookType[] AsyncHooks =
    [
        ScriptHookType.Workflow,
        ScriptHookType.AutoResponder
    ];

    public static IReadOnlyList<ScriptApiEntry> Entries { get; } =
    [
        // === client ===
        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "connect",
            Badge: "async",
            Signature: "await client.connect(profileName?)",
            InsertText: "connect(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.connect(\"Profile Name\");",
            SummaryMarkdown: "Connects a saved Connection profile by name (or the currently selected connection when omitted). Credentials from the OS keychain and TLS settings are applied automatically.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "disconnect",
            Badge: "async",
            Signature: "await client.disconnect()",
            InsertText: "disconnect()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "await client.disconnect();",
            SummaryMarkdown: "Cleanly disconnects the active MQTT session and updates the UI status bar.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "publish",
            Badge: "async",
            Signature: "await client.publish(topic, payload?, options?)",
            InsertText: "publish(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.publish(\"sensors/demo\", { value: 42 }, { qos: 1, retain: false });",
            SummaryMarkdown: "Publishes a `string`, JS object (serialized as JSON), `Uint8Array`, or `null` (empty payload). Optional `options`: `{ qos, retain, contentType, responseTopic, correlationData, userProperties }`.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "publishItem",
            Badge: "async",
            Signature: "await client.publishItem(name, overrides?)",
            InsertText: "publishItem(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.publishItem(\"Publish Template Name\");",
            SummaryMarkdown: "Publishes a saved template from the **Publish** page by name, optionally overriding `{ topic, payload, qos, retain, userProperties }`.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "subscribe",
            Badge: "async",
            Signature: "await client.subscribe(topicFilter, qos?)",
            InsertText: "subscribe(\"\", 0)",
            CursorOffsetFromEnd: 5,
            SnippetToInsert: "await client.subscribe(\"sensors/+/telemetry\", 1);",
            SummaryMarkdown: "Subscribes the active session to an MQTT topic filter (`+` and `#` wildcards supported) with QoS `0`, `1`, or `2`.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "subscribeItem",
            Badge: "async",
            Signature: "await client.subscribeItem(name)",
            InsertText: "subscribeItem(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.subscribeItem(\"Subscription Template Name\");",
            SummaryMarkdown: "Subscribes using a saved item from the **Subscribe** page (including NoLocal, RetainHandling, and User Properties).",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "unsubscribe",
            Badge: "async",
            Signature: "await client.unsubscribe(topicFilter)",
            InsertText: "unsubscribe(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.unsubscribe(\"sensors/+/telemetry\");",
            SummaryMarkdown: "Unsubscribes from the given topic filter.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "unsubscribeItem",
            Badge: "async",
            Signature: "await client.unsubscribeItem(name)",
            InsertText: "unsubscribeItem(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "await client.unsubscribeItem(\"Subscription Template Name\");",
            SummaryMarkdown: "Unsubscribes using a saved item name from the **Subscribe** page.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "waitForMessage",
            Badge: "async",
            Signature: "await client.waitForMessage(topicFilter?, timeoutMs?)",
            InsertText: "waitForMessage(\"#\", 5000)",
            CursorOffsetFromEnd: 8,
            SnippetToInsert: "const reply = await client.waitForMessage(\"devices/+/reply\", 5000);",
            SummaryMarkdown: "Waits for the next incoming MQTT message matching `topicFilter` within `timeoutMs` (or `{ topicFilter, timeoutMs, payloadContains }`) and returns a `message` object.",
            SupportedHooks: [ScriptHookType.Workflow]),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "isConnected",
            Badge: "prop",
            Signature: "client.isConnected : boolean",
            InsertText: "isConnected",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "client.isConnected",
            SummaryMarkdown: "`true` when an MQTT session is currently connected.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "activeConnectionName",
            Badge: "prop",
            Signature: "client.activeConnectionName : string | null",
            InsertText: "activeConnectionName",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "client.activeConnectionName",
            SummaryMarkdown: "Name of the currently connected profile, or `null` when disconnected.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "connections",
            Badge: "fn",
            Signature: "client.connections() : string[]",
            InsertText: "connections()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "const profiles = client.connections();",
            SummaryMarkdown: "Returns the names of all saved Connection profiles.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "publishItems",
            Badge: "fn",
            Signature: "client.publishItems() : string[]",
            InsertText: "publishItems()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "const templates = client.publishItems();",
            SummaryMarkdown: "Returns the names of all saved items on the **Publish** page.",
            SupportedHooks: ClientHooks),

        new(
            Category: "Client Control (`client`)",
            OwnerObject: "client",
            MemberName: "subscriptionItems",
            Badge: "fn",
            Signature: "client.subscriptionItems() : string[]",
            InsertText: "subscriptionItems()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "const subs = client.subscriptionItems();",
            SummaryMarkdown: "Returns the names of all saved items on the **Subscribe** page.",
            SupportedHooks: ClientHooks),

        // === message ===
        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "topic",
            Badge: "prop",
            Signature: "message.topic : string",
            InsertText: "topic",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.topic",
            SummaryMarkdown: "Full MQTT topic string (mutable inside **Publish Pre-Processor** scripts).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "payload",
            Badge: "prop",
            Signature: "message.payload : string",
            InsertText: "payload",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.payload",
            SummaryMarkdown: "UTF-8 decoded payload text (assignable in **Publish Pre-Processor** scripts).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "bytes",
            Badge: "prop",
            Signature: "message.bytes : Uint8Array",
            InsertText: "bytes",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "const view = new DataView(message.bytes.buffer);",
            SummaryMarkdown: "Raw payload bytes as a JavaScript `Uint8Array` (compatible with `DataView` for binary unpacking).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "json",
            Badge: "fn",
            Signature: "message.json() : any",
            InsertText: "json()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "const data = message.json();",
            SummaryMarkdown: "Parses the UTF-8 payload as JSON and returns the decoded JavaScript object or array.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "text",
            Badge: "fn",
            Signature: "message.text() : string",
            InsertText: "text()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.text()",
            SummaryMarkdown: "Returns the UTF-8 string representation of the payload.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "hex",
            Badge: "prop",
            Signature: "message.hex : string",
            InsertText: "hex",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.hex",
            SummaryMarkdown: "Uppercase hexadecimal representation of `message.bytes`.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "base64",
            Badge: "prop",
            Signature: "message.base64 : string",
            InsertText: "base64",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.base64",
            SummaryMarkdown: "Base64-encoded string of `message.bytes`.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "qos",
            Badge: "prop",
            Signature: "message.qos : 0 | 1 | 2",
            InsertText: "qos",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.qos",
            SummaryMarkdown: "MQTT Quality of Service level (`0`, `1`, or `2`).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "retain",
            Badge: "prop",
            Signature: "message.retain : boolean",
            InsertText: "retain",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.retain",
            SummaryMarkdown: "Whether the MQTT Retain flag is set.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "contentType",
            Badge: "prop",
            Signature: "message.contentType : string | null",
            InsertText: "contentType",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.contentType",
            SummaryMarkdown: "MQTT 5.0 Content Type header (e.g. `\"application/json\"`).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "responseTopic",
            Badge: "prop",
            Signature: "message.responseTopic : string | null",
            InsertText: "responseTopic",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.responseTopic",
            SummaryMarkdown: "MQTT 5.0 Response Topic for Request/Response interactions.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "correlationData",
            Badge: "prop",
            Signature: "message.correlationData : Uint8Array | null",
            InsertText: "correlationData",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.correlationData",
            SummaryMarkdown: "MQTT 5.0 Correlation Data bytes (`message.correlationDataText` provides the UTF-8 string).",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "userProperties",
            Badge: "prop",
            Signature: "message.userProperties : Record<string, string>",
            InsertText: "userProperties",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.userProperties[\"x-key\"] = \"value\";",
            SummaryMarkdown: "Key-value map of MQTT 5.0 User Properties.",
            SupportedHooks: AllHooks),

        new(
            Category: "MQTT Message (`message`)",
            OwnerObject: "message",
            MemberName: "timestamp",
            Badge: "prop",
            Signature: "message.timestamp : string",
            InsertText: "timestamp",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "message.timestamp",
            SummaryMarkdown: "ISO-8601 UTC timestamp when the message was captured.",
            SupportedHooks: AllHooks),

        // === state ===
        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "get",
            Badge: "fn",
            Signature: "state.get(key, defaultValue?)",
            InsertText: "get(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "const value = state.get(\"deviceState\", false);",
            SummaryMarkdown: "Reads a persisted in-memory session variable, or returns `defaultValue` when not set.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "set",
            Badge: "fn",
            Signature: "state.set(key, value)",
            InsertText: "set(\"\", )",
            CursorOffsetFromEnd: 4,
            SnippetToInsert: "state.set(\"deviceState\", { online: true });",
            SummaryMarkdown: "Stores a primitive, array, or plain object across script runs.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "increment",
            Badge: "fn",
            Signature: "state.increment(key, delta = 1) : number",
            InsertText: "increment(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "const seq = state.increment(\"counter\");",
            SummaryMarkdown: "Atomically increments a numeric counter in the session store and returns the updated value.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "remove",
            Badge: "fn",
            Signature: "state.remove(key) : boolean",
            InsertText: "remove(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "state.remove(\"counter\");",
            SummaryMarkdown: "Deletes a key from the session store.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "has",
            Badge: "fn",
            Signature: "state.has(key) : boolean",
            InsertText: "has(\"\")",
            CursorOffsetFromEnd: 2,
            SnippetToInsert: "state.has(\"counter\")",
            SummaryMarkdown: "Returns `true` if `key` exists in the session store.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "keys",
            Badge: "fn",
            Signature: "state.keys() : string[]",
            InsertText: "keys()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "state.keys()",
            SummaryMarkdown: "Returns all sorted key names currently stored in `state`.",
            SupportedHooks: AllHooks),

        new(
            Category: "Session Store (`state`)",
            OwnerObject: "state",
            MemberName: "clear",
            Badge: "fn",
            Signature: "state.clear()",
            InsertText: "clear()",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: "state.clear();",
            SummaryMarkdown: "Removes all entries from the in-memory session store.",
            SupportedHooks: AllHooks),

        // === Globals, Console & Timing ===
        new(
            Category: "Console & Timing",
            OwnerObject: "global",
            MemberName: "delay",
            Badge: "async",
            Signature: "await delay(milliseconds)",
            InsertText: "delay(500)",
            CursorOffsetFromEnd: 4,
            SnippetToInsert: "await delay(500);",
            SummaryMarkdown: "Asynchronously pauses execution for `milliseconds` (cancellable via the **Stop** button). Alias: `sleep(ms)`.",
            SupportedHooks: AsyncHooks),

        new(
            Category: "Console & Timing",
            OwnerObject: "console",
            MemberName: "log",
            Badge: "fn",
            Signature: "console.log(...values)",
            InsertText: "log()",
            CursorOffsetFromEnd: 1,
            SnippetToInsert: "console.log(\"Message:\", value);",
            SummaryMarkdown: "Writes formatted timestamped output to the Script Console (`console.warn` and `console.error` are also supported).",
            SupportedHooks: AllHooks),

        new(
            Category: "Console & Timing",
            OwnerObject: "console",
            MemberName: "warn",
            Badge: "fn",
            Signature: "console.warn(...values)",
            InsertText: "warn()",
            CursorOffsetFromEnd: 1,
            SnippetToInsert: "console.warn(\"Warning:\", details);",
            SummaryMarkdown: "Logs a `[WARN]` line to the Script Console.",
            SupportedHooks: AllHooks),

        new(
            Category: "Console & Timing",
            OwnerObject: "console",
            MemberName: "error",
            Badge: "fn",
            Signature: "console.error(...values)",
            InsertText: "error()",
            CursorOffsetFromEnd: 1,
            SnippetToInsert: "console.error(\"Failed:\", err);",
            SummaryMarkdown: "Logs an `[ERROR]` line to the Script Console.",
            SupportedHooks: AllHooks),

        new(
            Category: "Binary & JSON Helpers",
            OwnerObject: "global",
            MemberName: "DataView",
            Badge: "class",
            Signature: "new DataView(message.bytes.buffer)",
            InsertText: "DataView(message.bytes.buffer)",
            CursorOffsetFromEnd: 0,
            SnippetToInsert: """
                const view = new DataView(message.bytes.buffer);
                const value = view.getInt16(0, true);
                """,
            SummaryMarkdown: "Reads signed/unsigned integers and floats (`getInt16`, `getUint16`, `getInt32`, `getFloat32`) with explicit endianness (`true` = little-endian).",
            SupportedHooks: MessageHooks)
    ];

    public static string GetModeOverviewMarkdown(ScriptHookType hookType)
    {
        return hookType switch
        {
            ScriptHookType.Workflow => """
                ### Workflow Mode
                Automates full MQTT test scenarios using top-level `await`.
                - **Globals:** `client`, `state`, `console`, `delay(ms)`
                - **Return:** Optional value or object printed as `[RESULT]` in the console and preview pane.
                """,

            ScriptHookType.PayloadDecoder => """
                ### Payload Decoder Mode
                Transforms incoming binary or custom payloads for **Inflight** and **Topic Explorer**.
                - **Globals:** `message`, `state`, `console`
                - **Return:** Return a JS **object/array** (formatted & highlighted as JSON), a **string**, or `null` to fall back to built-in format detection.
                """,

            ScriptHookType.PublishPreProcessor => """
                ### Publish Pre-Processor Mode
                Runs right before an outgoing message is sent from the **Publish** page.
                - **Globals:** `message`, `state`, `console`
                - **Behavior:** Mutate `message.payload`, `message.topic`, or `message.userProperties` in place, or return `{ cancel: true }` / `false` to abort publishing.
                """,

            ScriptHookType.AutoResponder => """
                ### Auto-Responder Mode
                Simulates stateful IoT devices on matching incoming topics.
                - **Globals:** `message`, `client`, `state`, `console`, `delay(ms)`
                - **Return:** Return `{ topic?, payload, qos?, retain? }` (or an array of replies). If `topic` is omitted, MQTT 5 `message.responseTopic` & `correlationData` are used automatically.
                """,

            _ => string.Empty
        };
    }
}
