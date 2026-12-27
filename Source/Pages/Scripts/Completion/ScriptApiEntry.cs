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
