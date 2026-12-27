using System.Threading.Channels;
using Microsoft.Extensions.Logging;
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
    readonly ILogger<ScriptAutoResponderService> _logger;
    readonly SelfEchoRateGuard _echoRateGuard = new(MaxTriggersPerSecond, SelfEchoWindow);

    IDisposable? _streamSubscription;
    CancellationTokenSource? _sessionCts;
    Channel<(ScriptDefinition Hook, ScriptMqttMessage Message)>? _triggerChannel;
    Task? _workerTask;

    public ScriptAutoResponderService(
        IMqttClientService mqttClientService,
        IScriptHookService hookService,
        IScriptEngineService engineService,
        IScriptClientAdapter clientAdapter,
        ILogger<ScriptAutoResponderService> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _engineService = engineService ?? throw new ArgumentNullException(nameof(engineService));
        _clientAdapter = clientAdapter ?? throw new ArgumentNullException(nameof(clientAdapter));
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

    void OnMessageStreamDisconnected() => StopSession();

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
        _echoRateGuard.Clear();
    }

    void OnIncomingMessage(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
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

        if (_echoRateGuard.ConsumeIfRecentSelfEcho(scriptMessage.Topic, scriptMessage.PayloadBytes))
        {
            return;
        }

        if (!_echoRateGuard.TryAcquireRateSlot())
        {
            _logger.LogWarning(
                "Auto-responder rate limit ({MaxPerSec}/s) reached; skipping message on '{Topic}'.",
                MaxTriggersPerSecond,
                scriptMessage.Topic);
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
        var guardedAdapter = new EchoTrackingClientAdapter(_clientAdapter, _echoRateGuard.RecordOutgoingEcho);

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
                                _echoRateGuard.RecordOutgoingEcho(reply.Topic, reply.PayloadBytes);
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
}
