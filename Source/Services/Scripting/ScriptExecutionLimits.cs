namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptExecutionLimits
{
    public static ScriptExecutionLimits Default { get; } = new();

    public TimeSpan HookTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan WorkflowTimeout { get; init; } = TimeSpan.FromMinutes(5);

    public long MaxMemoryBytes { get; init; } = 64L * 1024L * 1024L;

    public int MaxRecursionDepth { get; init; } = 128;

    public int MaxHookStatements { get; init; } = 100_000;

    public int MaxWorkflowStatements { get; init; } = 2_000_000;
}
