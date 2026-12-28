using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Completion;

public static partial class ScriptApiCatalog
{
    static ScriptApiEntry[] BuildClientEntries() =>
    [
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
            SupportedHooks: ClientHooks)
    ];
}
