using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.State;

public sealed class ScriptState
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    public string? Code { get; set; }

    public ScriptHookType HookType { get; set; }

    public bool IsEnabled { get; set; }

    public string? TopicFilter { get; set; }

    public string? SampleTopic { get; set; }

    public string? SamplePayload { get; set; }

    public bool SampleIsHex { get; set; }

    public string? SampleResponseTopic { get; set; }
}
