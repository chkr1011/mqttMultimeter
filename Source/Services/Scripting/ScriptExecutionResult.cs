namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptExecutionResult
{
    public bool IsSuccess { get; init; }

    public bool IsCanceled { get; init; }

    public object? ReturnValue { get; init; }

    public string? FormattedReturnValue { get; init; }

    public string? ErrorMessage { get; init; }

    public TimeSpan Duration { get; init; }

    public IReadOnlyList<string> Logs { get; init; } = [];
}
