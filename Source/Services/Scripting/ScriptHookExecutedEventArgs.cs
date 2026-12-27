namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptHookExecutedEventArgs : EventArgs
{
    public required Guid ScriptId { get; init; }

    public required string ScriptName { get; init; }

    public required ScriptHookType HookType { get; init; }

    public required bool IsSuccess { get; init; }

    public required TimeSpan Duration { get; init; }

    public IReadOnlyList<string> Logs { get; init; } = [];

    public string? ErrorMessage { get; init; }

    public string? Summary { get; init; }
}
