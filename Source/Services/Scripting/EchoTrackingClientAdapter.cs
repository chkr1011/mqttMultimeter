namespace mqttMultimeter.Services.Scripting;

internal sealed class EchoTrackingClientAdapter(
    IScriptClientAdapter inner,
    Action<string, byte[]> onOutgoingPublish) : DelegatingScriptClientAdapter(inner)
{
    public override Task<ScriptPublishResult> PublishAsync(
        ScriptPublishRequest request,
        CancellationToken cancellationToken = default)
    {
        onOutgoingPublish(request.Topic, request.PayloadBytes);
        return base.PublishAsync(request, cancellationToken);
    }

    public override Task<ScriptPublishResult> PublishItemAsync(
        string itemName,
        ScriptPublishOverrides? overrides = null,
        CancellationToken cancellationToken = default)
    {
        if (overrides is { Topic: not null, PayloadBytes: not null })
        {
            onOutgoingPublish(overrides.Topic, overrides.PayloadBytes);
        }

        return base.PublishItemAsync(itemName, overrides, cancellationToken);
    }
}
