namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptDecodeResult
{
    public bool IsSuccess { get; init; }

    public bool Handled { get; init; }

    public string? FormattedText { get; init; }

    public bool IsJson { get; init; }

    public string? ErrorMessage { get; init; }

    public TimeSpan Duration { get; init; }

    public IReadOnlyList<string> Logs { get; init; } = [];
}

public sealed class ScriptPreProcessResult
{
    public bool IsSuccess { get; init; }

    public bool IsCanceled { get; init; }

    public ScriptMqttMessage Message { get; init; } = new();

    public string? ErrorMessage { get; init; }

    public TimeSpan Duration { get; init; }

    public IReadOnlyList<string> Logs { get; init; } = [];
}

public sealed class ScriptAutoResponderResult
{
    public bool IsSuccess { get; init; }

    public IReadOnlyList<ScriptPublishRequest> Replies { get; init; } = [];

    public int DirectPublishCount { get; init; }

    public string? ErrorMessage { get; init; }

    public TimeSpan Duration { get; init; }

    public IReadOnlyList<string> Logs { get; init; } = [];
}

public interface IScriptEngineService
{
    Task<ScriptExecutionResult> ExecuteWorkflowAsync(
        string code,
        IScriptClientAdapter? clientAdapter = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default);

    ScriptDecodeResult DecodePayload(
        string code,
        ScriptMqttMessage message,
        Action<string>? onLogLine = null);

    ScriptPreProcessResult PreProcessPublish(
        string code,
        ScriptMqttMessage outgoingMessage,
        Action<string>? onLogLine = null);

    Task<ScriptAutoResponderResult> ExecuteAutoResponderAsync(
        string code,
        ScriptMqttMessage incomingMessage,
        IScriptClientAdapter? clientAdapter = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default);
}
