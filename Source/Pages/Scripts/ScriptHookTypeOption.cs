using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts;

public sealed record ScriptHookTypeOption(
    ScriptHookType Value,
    string DisplayName,
    string BadgeText,
    string HintText)
{
    public static IReadOnlyList<ScriptHookTypeOption> All { get; } =
    [
        new ScriptHookTypeOption(
            ScriptHookType.Workflow,
            "Workflow (Client Automation)",
            "WORKFLOW",
            "Run manually to automate connections, subscriptions, publishes, and response assertions via `client` and `state`."),
        new ScriptHookTypeOption(
            ScriptHookType.PayloadDecoder,
            "Payload Decoder",
            "DECODER",
            "Converts incoming `message.bytes` / `message.payload` into formatted JSON or text inside the Payload Inspector."),
        new ScriptHookTypeOption(
            ScriptHookType.PublishPreProcessor,
            "Publish Pre-Processor",
            "PRE-PUBLISH",
            "Transforms outgoing `message.payload`, `message.topic`, or `message.userProperties` right before publishing."),
        new ScriptHookTypeOption(
            ScriptHookType.AutoResponder,
            "Auto-Responder (Mock Device)",
            "RESPONDER",
            "Automatically replies to matching incoming messages using `return { topic, payload }` or `await client.publish(...)`.")
    ];

    public static ScriptHookTypeOption FromValue(ScriptHookType hookType)
    {
        return All.FirstOrDefault(o => o.Value == hookType) ?? All[0];
    }
}
