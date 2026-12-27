using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;

namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptAutoResponderService : IDisposable
{
    const int MaxQueuedTriggers = 256;
    const int MaxTriggersPerSecond = 50;
    static readonly TimeSpan SelfEchoWindow = TimeSpan.FromMilliseconds(1500);

    readonly IMqttClientService _mqttClientService;
    readonly IScriptHookService _hookService;
    readonly IScriptEngineService _engineService;
    readonly IScriptClientAdapter _clientAdapter;
    readonly DropReporter _dropReporter;
    readonly ILogger<ScriptAutoResponderService> _logger;
    readonly ConcurrentDictionary<EchoFingerprint, long> _recentOutgoingEchoes = new();

    IDisposable? _streamSubscription;
    CancellationTokenSource? _sessionCts;
    Channel<(ScriptDefinition Hook, ScriptMqttMessage Message)>? _triggerChannel;
    Task? _workerTask;

    long _rateWindowSecond;
    int _rateWindowCount;

    public ScriptAutoResponderService(
        IMqttClientService mqttClientService,
        IScriptHookService hookService,
        IScriptEngineService engineService,
        IScriptClientAdapter clientAdapter,
        DropReporter dropReporter,
        ILogger<ScriptAutoResponderService> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _engineService = engineService ?? throw new ArgumentNullException(nameof(engineService));
        _clientAdapter = clientAdapter ?? throw new ArgumentNullException(nameof(clientAdapter));
        _dropReporter = dropReporter ?? throw new ArgumentNullException(nameof(dropReporter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
    }

    public void Dispose()
    {
        _mqttClientService.MessageStreamConnected -= OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected -= OnMessageStreamDisconnected;
        StopSession();
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        StopSession();

        _sessionCts = new CancellationTokenSource();
        _triggerChannel = Channel.CreateBounded<(ScriptDefinition, ScriptMqttMessage)>(
            new BoundedChannelOptions(MaxQueuedTriggers)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

        var token = _sessionCts.Token;
        var reader = _triggerChannel.Reader;
        _workerTask = Task.Run(() => ProcessTriggersAsync(reader, token), token);
        _streamSubscription = args.Stream.Subscribe(OnIncomingMessage);
    }

    void OnMessageStreamDisconnected()
    {
        StopSession();
    }

    void StopSession()
    {
        _streamSubscription?.Dispose();
        _streamSubscription = null;

        _triggerChannel?.Writer.TryComplete();
        _triggerChannel = null;

        if (_sessionCts is not null)
        {
            _sessionCts.Cancel();
            _sessionCts.Dispose();
            _sessionCts = null;
        }

        _workerTask = null;
        _recentOutgoingEchoes.Clear();
    }

    void OnIncomingMessage(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        // Fast O(1) exit when no auto-responder scripts are enabled.
        if (_hookService.GetEnabledHooks(ScriptHookType.AutoResponder).Count == 0)
        {
            return;
        }

        var appMessage = eventArgs.ApplicationMessage;
        if (appMessage is null)
        {
            return;
        }

        if (_mqttClientService.IsSysTopicIsolationEnabled &&
            appMessage.Topic.StartsWith("$SYS/", StringComparison.Ordinal))
        {
            return;
        }

        // Loop protection #1: MQTT 5.0 origin user property
        if (ScriptMqttMessage.IsAutoResponderMessage(appMessage))
        {
            return;
        }

        var matchingHooks = _hookService.GetMatchingHooks(ScriptHookType.AutoResponder, appMessage.Topic);
        if (matchingHooks.Count == 0)
        {
            return;
        }

        var scriptMessage = ScriptMqttMessage.FromApplicationMessage(appMessage);

        // Loop protection #2: MQTT 3.1.1 recent outgoing echo fingerprint check
        if (ConsumeIfRecentSelfEcho(scriptMessage.Topic, scriptMessage.PayloadBytes))
        {
            return;
        }

        // Loop protection #3: Sliding rate cap per second
        if (!TryAcquireRateSlot())
        {
            _dropReporter.CountSkippedAutoResponderMessage();
            return;
        }

        var writer = _triggerChannel?.Writer;
        if (writer is null)
        {
            return;
        }

        foreach (var hook in matchingHooks)
        {
            writer.TryWrite((hook, scriptMessage));
        }
    }

    async Task ProcessTriggersAsync(
        ChannelReader<(ScriptDefinition Hook, ScriptMqttMessage Message)> reader,
        CancellationToken cancellationToken)
    {
        var guardedAdapter = new EchoTrackingClientAdapter(_clientAdapter, RecordOutgoingEcho);

        try
        {
            while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (reader.TryRead(out var item))
                {
                    if (!_mqttClientService.IsConnected)
                    {
                        continue;
                    }

                    var (hook, incoming) = item;
                    var result = await _engineService.ExecuteAutoResponderAsync(
                        hook.Code,
                        incoming,
                        guardedAdapter,
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    var sentCount = result.DirectPublishCount;
                    if (result.IsSuccess && result.Replies.Count > 0 && _mqttClientService.IsConnected)
                    {
                        foreach (var reply in result.Replies)
                        {
                            try
                            {
                                RecordOutgoingEcho(reply.Topic, reply.PayloadBytes);
                                await _clientAdapter.PublishAsync(reply, cancellationToken).ConfigureAwait(false);
                                sentCount++;
                            }
                            catch (Exception pubEx) when (pubEx is not OperationCanceledException)
                            {
                                _logger.LogWarning(pubEx, "Failed to publish auto-responder reply for '{ScriptName}'.", hook.Name);
                            }
                        }
                    }

                    _hookService.NotifyHookExecuted(new ScriptHookExecutedEventArgs
                    {
                        ScriptId = hook.Id,
                        ScriptName = hook.Name,
                        HookType = ScriptHookType.AutoResponder,
                        IsSuccess = result.IsSuccess,
                        Duration = result.Duration,
                        Logs = result.Logs,
                        ErrorMessage = result.ErrorMessage,
                        Summary = result.IsSuccess
                            ? $"Triggered by '{incoming.Topic}' ({sentCount} {(sentCount == 1 ? "reply" : "replies")} sent)"
                            : $"Auto-responder error on '{incoming.Topic}'"
                    });
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on disconnect.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in auto-responder background loop.");
        }
    }

    void RecordOutgoingEcho(string topic, byte[] payload)
    {
        PruneExpiredEchoes();
        var fp = new EchoFingerprint(topic, ComputeFastHash(payload), payload.Length);
        _recentOutgoingEchoes[fp] = Environment.TickCount64 + (long)SelfEchoWindow.TotalMilliseconds;
    }

    bool ConsumeIfRecentSelfEcho(string topic, byte[] payload)
    {
        if (_recentOutgoingEchoes.IsEmpty)
        {
            return false;
        }

        var fp = new EchoFingerprint(topic, ComputeFastHash(payload), payload.Length);
        if (_recentOutgoingEchoes.TryRemove(fp, out var expiresAt))
        {
            return Environment.TickCount64 <= expiresAt;
        }

        return false;
    }

    void PruneExpiredEchoes()
    {
        if (_recentOutgoingEchoes.Count < 64)
        {
            return;
        }

        var now = Environment.TickCount64;
        foreach (var kvp in _recentOutgoingEchoes)
        {
            if (kvp.Value < now)
            {
                _recentOutgoingEchoes.TryRemove(kvp.Key, out _);
            }
        }
    }

    bool TryAcquireRateSlot()
    {
        var currentSecond = Environment.TickCount64 / 1000;
        var window = Interlocked.Read(ref _rateWindowSecond);
        if (window != currentSecond)
        {
            Interlocked.Exchange(ref _rateWindowSecond, currentSecond);
            Interlocked.Exchange(ref _rateWindowCount, 1);
            return true;
        }

        return Interlocked.Increment(ref _rateWindowCount) <= MaxTriggersPerSecond;
    }

    static int ComputeFastHash(byte[] bytes)
    {
        var hash = new HashCode();
        hash.AddBytes(bytes);
        return hash.ToHashCode();
    }

    readonly record struct EchoFingerprint(string Topic, int PayloadHash, int Length);

    sealed class EchoTrackingClientAdapter(
        IScriptClientAdapter inner,
        Action<string, byte[]> onOutgoingPublish) : IScriptClientAdapter
    {
        public bool IsConnected => inner.IsConnected;

        public string? ActiveConnectionName => inner.ActiveConnectionName;

        public string[] GetConnectionNames() => inner.GetConnectionNames();

        public string[] GetPublishItemNames() => inner.GetPublishItemNames();

        public string[] GetSubscriptionItemNames() => inner.GetSubscriptionItemNames();

        public Task<ScriptConnectResult> ConnectAsync(string? connectionName = null, CancellationToken cancellationToken = default) =>
            inner.ConnectAsync(connectionName, cancellationToken);

        public Task DisconnectAsync(CancellationToken cancellationToken = default) =>
            inner.DisconnectAsync(cancellationToken);

        public Task<ScriptPublishResult> PublishAsync(ScriptPublishRequest request, CancellationToken cancellationToken = default)
        {
            onOutgoingPublish(request.Topic, request.PayloadBytes);
            return inner.PublishAsync(request, cancellationToken);
        }

        public Task<ScriptPublishResult> PublishItemAsync(string itemName, ScriptPublishOverrides? overrides = null, CancellationToken cancellationToken = default)
        {
            if (overrides is { Topic: not null, PayloadBytes: not null })
            {
                onOutgoingPublish(overrides.Topic, overrides.PayloadBytes);
            }

            return inner.PublishItemAsync(itemName, overrides, cancellationToken);
        }

        public Task<ScriptSubscribeResult> SubscribeAsync(string topicFilter, int qos = 0, CancellationToken cancellationToken = default) =>
            inner.SubscribeAsync(topicFilter, qos, cancellationToken);

        public Task<ScriptSubscribeResult> SubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
            inner.SubscribeItemAsync(itemName, cancellationToken);

        public Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default) =>
            inner.UnsubscribeAsync(topicFilter, cancellationToken);

        public Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
            inner.UnsubscribeItemAsync(itemName, cancellationToken);

        public Task<ScriptMqttMessage> WaitForMessageAsync(string topicFilter = "#", int timeoutMs = 10000, Func<ScriptMqttMessage, bool>? predicate = null, CancellationToken cancellationToken = default) =>
            inner.WaitForMessageAsync(topicFilter, timeoutMs, predicate, cancellationToken);
    }
}
