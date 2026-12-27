namespace mqttMultimeter.Services.Scripting;

internal abstract class DelegatingScriptClientAdapter(IScriptClientAdapter inner) : IScriptClientAdapter
{
    protected IScriptClientAdapter Inner { get; } = inner ?? throw new ArgumentNullException(nameof(inner));

    public virtual bool IsConnected => Inner.IsConnected;

    public virtual string? ActiveConnectionName => Inner.ActiveConnectionName;

    public virtual string[] GetConnectionNames() => Inner.GetConnectionNames();

    public virtual string[] GetPublishItemNames() => Inner.GetPublishItemNames();

    public virtual string[] GetSubscriptionItemNames() => Inner.GetSubscriptionItemNames();

    public virtual Task<ScriptConnectResult> ConnectAsync(
        string? connectionName = null,
        CancellationToken cancellationToken = default) =>
        Inner.ConnectAsync(connectionName, cancellationToken);

    public virtual Task DisconnectAsync(CancellationToken cancellationToken = default) =>
        Inner.DisconnectAsync(cancellationToken);

    public virtual Task<ScriptPublishResult> PublishAsync(
        ScriptPublishRequest request,
        CancellationToken cancellationToken = default) =>
        Inner.PublishAsync(request, cancellationToken);

    public virtual Task<ScriptPublishResult> PublishItemAsync(
        string itemName,
        ScriptPublishOverrides? overrides = null,
        CancellationToken cancellationToken = default) =>
        Inner.PublishItemAsync(itemName, overrides, cancellationToken);

    public virtual Task<ScriptSubscribeResult> SubscribeAsync(
        string topicFilter,
        int qos = 0,
        CancellationToken cancellationToken = default) =>
        Inner.SubscribeAsync(topicFilter, qos, cancellationToken);

    public virtual Task<ScriptSubscribeResult> SubscribeItemAsync(
        string itemName,
        CancellationToken cancellationToken = default) =>
        Inner.SubscribeItemAsync(itemName, cancellationToken);

    public virtual Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default) =>
        Inner.UnsubscribeAsync(topicFilter, cancellationToken);

    public virtual Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
        Inner.UnsubscribeItemAsync(itemName, cancellationToken);

    public virtual Task<ScriptMqttMessage> WaitForMessageAsync(
        string topicFilter = "#",
        int timeoutMs = 10_000,
        Func<ScriptMqttMessage, bool>? predicate = null,
        CancellationToken cancellationToken = default) =>
        Inner.WaitForMessageAsync(topicFilter, timeoutMs, predicate, cancellationToken);
}
