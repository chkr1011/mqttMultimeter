namespace mqttMultimeter.Pages.Scripts.Completion;

public static partial class ScriptApiCatalog
{
    static ScriptApiEntry[] BuildMessageEntries() =>
    [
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
            SupportedHooks: AllHooks)
    ];
}
