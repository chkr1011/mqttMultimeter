namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptPublishRequest
{
    public required string Topic { get; init; }

    public byte[] PayloadBytes { get; init; } = [];

    public int Qos { get; init; }

    public bool Retain { get; init; }

    public string? ContentType { get; init; }

    public string? ResponseTopic { get; init; }

    public byte[]? CorrelationData { get; init; }

    public uint MessageExpiryInterval { get; init; }

    public int PayloadFormatIndicator { get; init; }

    public IReadOnlyDictionary<string, string>? UserProperties { get; init; }

    public bool MarkAsAutoResponder { get; init; }
}

public sealed class ScriptPublishOverrides
{
    public string? Topic { get; init; }

    public byte[]? PayloadBytes { get; init; }

    public int? Qos { get; init; }

    public bool? Retain { get; init; }

    public string? ContentType { get; init; }

    public string? ResponseTopic { get; init; }

    public byte[]? CorrelationData { get; init; }

    public IReadOnlyDictionary<string, string>? UserProperties { get; init; }
}

public sealed record ScriptConnectResult(
    bool IsSuccess,
    string ConnectionName,
    string ResultCode,
    string? ReasonString);

public sealed record ScriptPublishResult(
    bool IsSuccess,
    string ReasonCode,
    string? ReasonString,
    ushort? PacketIdentifier);

public sealed record ScriptSubscribeResult(
    bool IsSuccess,
    string TopicFilter,
    string ResultCode,
    string? ReasonString);

public interface IScriptClientAdapter
{
    bool IsConnected { get; }

    string? ActiveConnectionName { get; }

    string[] GetConnectionNames();

    string[] GetPublishItemNames();

    string[] GetSubscriptionItemNames();

    Task<ScriptConnectResult> ConnectAsync(string? connectionName = null, CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task<ScriptPublishResult> PublishAsync(ScriptPublishRequest request, CancellationToken cancellationToken = default);

    Task<ScriptPublishResult> PublishItemAsync(
        string itemName,
        ScriptPublishOverrides? overrides = null,
        CancellationToken cancellationToken = default);

    Task<ScriptSubscribeResult> SubscribeAsync(
        string topicFilter,
        int qos = 0,
        CancellationToken cancellationToken = default);

    Task<ScriptSubscribeResult> SubscribeItemAsync(
        string itemName,
        CancellationToken cancellationToken = default);

    Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default);

    Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default);

    Task<ScriptMqttMessage> WaitForMessageAsync(
        string topicFilter = "#",
        int timeoutMs = 10_000,
        Func<ScriptMqttMessage, bool>? predicate = null,
        CancellationToken cancellationToken = default);
}
