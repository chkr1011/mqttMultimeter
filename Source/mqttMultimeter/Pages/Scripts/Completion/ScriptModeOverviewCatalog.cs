using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Completion;

public static class ScriptModeOverviewCatalog
{
    public static string GetOverviewMarkdown(ScriptHookType hookType)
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
