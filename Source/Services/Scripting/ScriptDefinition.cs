namespace mqttMultimeter.Services.Scripting;

public sealed record ScriptDefinition(
    Guid Id,
    string Name,
    string Code,
    ScriptHookType HookType,
    bool IsEnabled,
    string TopicFilter);
