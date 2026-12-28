namespace mqttMultimeter.Pages.Scripts.Completion;

public static partial class ScriptApiCatalog
{
    static ScriptApiEntry[] BuildStateAndGlobalEntries() =>
    [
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
}
