using MQTTnet;

namespace mqttMultimeter.Services.Scripting;

public interface IScriptHookService
{
    event EventHandler? HooksChanged;

    event EventHandler<ScriptHookExecutedEventArgs>? HookExecuted;

    void UpdateDefinitions(IEnumerable<ScriptDefinition> definitions);

    IReadOnlyList<ScriptDefinition> GetEnabledHooks(ScriptHookType hookType);

    IReadOnlyList<ScriptDefinition> GetMatchingHooks(ScriptHookType hookType, string? topic);

    (ScriptDefinition Decoder, ScriptDecodeResult Result)? TryAutoDecodePayload(byte[] payload, MqttApplicationMessage? contextMessage);

    ScriptDecodeResult DecodeWithScript(Guid scriptId, byte[] payload, MqttApplicationMessage? contextMessage);

    MqttApplicationMessage ApplyPublishPreProcessors(MqttApplicationMessage message);

    void NotifyHookExecuted(ScriptHookExecutedEventArgs args);
}
