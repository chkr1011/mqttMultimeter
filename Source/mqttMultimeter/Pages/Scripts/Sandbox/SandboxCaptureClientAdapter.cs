using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Sandbox;

internal sealed class SandboxCaptureClientAdapter : IScriptClientAdapter
{
    public List<ScriptPublishRequest> CapturedPublishes { get; } = [];

    public bool IsConnected => true;

    public string? ActiveConnectionName => "Sandbox";

    public string[] GetConnectionNames() => ["Sandbox"];

    public string[] GetPublishItemNames() => [];

    public string[] GetSubscriptionItemNames() => [];

    public Task<ScriptConnectResult> ConnectAsync(string? connectionName = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ScriptConnectResult(true, connectionName ?? "Sandbox", "Success", null));

    public Task DisconnectAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<ScriptPublishResult> PublishAsync(ScriptPublishRequest request, CancellationToken cancellationToken = default)
    {
        CapturedPublishes.Add(request);
        return Task.FromResult(new ScriptPublishResult(true, "Success", null, 1));
    }

    public Task<ScriptPublishResult> PublishItemAsync(string itemName, ScriptPublishOverrides? overrides = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ScriptPublishResult(true, "Success", null, 1));

    public Task<ScriptSubscribeResult> SubscribeAsync(string topicFilter, int qos = 0, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ScriptSubscribeResult(true, topicFilter, "GrantedQoS0", null));

    public Task<ScriptSubscribeResult> SubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ScriptSubscribeResult(true, itemName, "GrantedQoS0", null));

    public Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<ScriptMqttMessage> WaitForMessageAsync(
        string topicFilter = "#",
        int timeoutMs = 10000,
        Func<ScriptMqttMessage, bool>? predicate = null,
        CancellationToken cancellationToken = default) =>
        Task.FromException<ScriptMqttMessage>(new TimeoutException("waitForMessage is not available in offline hook sandbox mode."));
}
