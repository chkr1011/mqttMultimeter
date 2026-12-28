using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Completion;

public static partial class ScriptApiCatalog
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
        .. BuildClientEntries(),
        .. BuildMessageEntries(),
        .. BuildStateAndGlobalEntries()
    ];

    public static string GetModeOverviewMarkdown(ScriptHookType hookType) =>
        ScriptModeOverviewCatalog.GetOverviewMarkdown(hookType);
}
