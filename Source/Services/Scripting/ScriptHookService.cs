using Microsoft.Extensions.Logging;
using MQTTnet;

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

public interface IScriptHookService
{
    event EventHandler? HooksChanged;

    event EventHandler<ScriptHookExecutedEventArgs>? HookExecuted;

    void UpdateDefinitions(IEnumerable<ScriptDefinition> definitions);

    IReadOnlyList<ScriptDefinition> GetEnabledHooks(ScriptHookType hookType);

    IReadOnlyList<ScriptDefinition> GetMatchingHooks(ScriptHookType hookType, string? topic);

    (ScriptDefinition Decoder, ScriptDecodeResult Result)? TryAutoDecodePayload(byte[] payload, MqttApplicationMessage? contextMessage);

    ScriptDecodeResult DecodeWithScript(Guid scriptId, byte[] payload, MqttApplicationMessage? contextMessage);

    MqttApplicationMessage ApplyPublishPreProcessors(MqttApplicationMessage message);

    void NotifyHookExecuted(ScriptHookExecutedEventArgs args);
}

public sealed class ScriptHookService : IScriptHookService
{
    readonly IScriptEngineService _engineService;
    readonly ILogger<ScriptHookService> _logger;

    volatile ScriptDefinition[] _definitions = [];

    public ScriptHookService(IScriptEngineService engineService, ILogger<ScriptHookService> logger)
    {
        _engineService = engineService ?? throw new ArgumentNullException(nameof(engineService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Current = this;
    }

    public static IScriptHookService? Current { get; internal set; }

    public event EventHandler? HooksChanged;

    public event EventHandler<ScriptHookExecutedEventArgs>? HookExecuted;

    public void UpdateDefinitions(IEnumerable<ScriptDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        _definitions = [.. definitions];
        HooksChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<ScriptDefinition> GetEnabledHooks(ScriptHookType hookType)
    {
        var snapshot = _definitions;
        if (snapshot.Length == 0)
        {
            return [];
        }

        var matches = new List<ScriptDefinition>();
        foreach (var def in snapshot)
        {
            if (def.IsEnabled && def.HookType == hookType)
            {
                matches.Add(def);
            }
        }

        return matches;
    }

    public IReadOnlyList<ScriptDefinition> GetMatchingHooks(ScriptHookType hookType, string? topic)
    {
        var snapshot = _definitions;
        if (snapshot.Length == 0)
        {
            return [];
        }

        var matches = new List<ScriptDefinition>();
        foreach (var def in snapshot)
        {
            if (def.IsEnabled && def.HookType == hookType && ScriptTopicMatcher.IsMatch(topic, def.TopicFilter))
            {
                matches.Add(def);
            }
        }

        return matches;
    }

    public (ScriptDefinition Decoder, ScriptDecodeResult Result)? TryAutoDecodePayload(
        byte[] payload,
        MqttApplicationMessage? contextMessage)
    {
        if (payload.Length == 0)
        {
            return null;
        }

        var topic = contextMessage?.Topic;
        var decoders = GetMatchingHooks(ScriptHookType.PayloadDecoder, topic);
        if (decoders.Count == 0)
        {
            return null;
        }

        var scriptMessage = BuildDecodeContextMessage(payload, contextMessage);
        foreach (var decoder in decoders)
        {
            var result = _engineService.DecodePayload(decoder.Code, scriptMessage);
            NotifyHookExecuted(new ScriptHookExecutedEventArgs
            {
                ScriptId = decoder.Id,
                ScriptName = decoder.Name,
                HookType = ScriptHookType.PayloadDecoder,
                IsSuccess = result.IsSuccess,
                Duration = result.Duration,
                Logs = result.Logs,
                ErrorMessage = result.ErrorMessage,
                Summary = result.IsSuccess
                    ? (result.Handled ? $"Decoded '{scriptMessage.Topic}'" : $"Skipped '{scriptMessage.Topic}' (returned null/undefined)")
                    : $"Decoder error on '{scriptMessage.Topic}'"
            });

            if (result.IsSuccess && result.Handled)
            {
                return (decoder, result);
            }
        }

        return null;
    }

    public ScriptDecodeResult DecodeWithScript(Guid scriptId, byte[] payload, MqttApplicationMessage? contextMessage)
    {
        var snapshot = _definitions;
        var decoder = snapshot.FirstOrDefault(d => d.Id == scriptId && d.HookType == ScriptHookType.PayloadDecoder);
        if (decoder is null)
        {
            return new ScriptDecodeResult
            {
                IsSuccess = false,
                ErrorMessage = "Selected payload decoder script is no longer available."
            };
        }

        var scriptMessage = BuildDecodeContextMessage(payload, contextMessage);
        var result = _engineService.DecodePayload(decoder.Code, scriptMessage);

        NotifyHookExecuted(new ScriptHookExecutedEventArgs
        {
            ScriptId = decoder.Id,
            ScriptName = decoder.Name,
            HookType = ScriptHookType.PayloadDecoder,
            IsSuccess = result.IsSuccess,
            Duration = result.Duration,
            Logs = result.Logs,
            ErrorMessage = result.ErrorMessage,
            Summary = result.IsSuccess ? $"Decoded '{scriptMessage.Topic}'" : $"Decoder error on '{scriptMessage.Topic}'"
        });

        return result;
    }

    public MqttApplicationMessage ApplyPublishPreProcessors(MqttApplicationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var hooks = GetMatchingHooks(ScriptHookType.PublishPreProcessor, message.Topic);
        if (hooks.Count == 0)
        {
            return message;
        }

        var current = ScriptMqttMessage.FromApplicationMessage(message);
        foreach (var hook in hooks)
        {
            var result = _engineService.PreProcessPublish(hook.Code, current);
            NotifyHookExecuted(new ScriptHookExecutedEventArgs
            {
                ScriptId = hook.Id,
                ScriptName = hook.Name,
                HookType = ScriptHookType.PublishPreProcessor,
                IsSuccess = result.IsSuccess,
                Duration = result.Duration,
                Logs = result.Logs,
                ErrorMessage = result.ErrorMessage,
                Summary = result.IsCanceled
                    ? $"Canceled publish to '{current.Topic}'"
                    : (result.IsSuccess ? $"Pre-processed publish to '{result.Message.Topic}'" : $"Pre-processor error on '{current.Topic}'")
            });

            if (result.IsCanceled)
            {
                throw new OperationCanceledException($"Publish was canceled by pre-processor script '{hook.Name}'.");
            }

            if (result.IsSuccess)
            {
                current = result.Message;
            }
            else
            {
                _logger.LogWarning("Publish pre-processor script '{ScriptName}' failed: {Error}", hook.Name, result.ErrorMessage);
            }
        }

        return current.ToApplicationMessage();
    }

    public void NotifyHookExecuted(ScriptHookExecutedEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        HookExecuted?.Invoke(this, args);
    }

    static ScriptMqttMessage BuildDecodeContextMessage(byte[] payload, MqttApplicationMessage? contextMessage)
    {
        if (contextMessage is not null)
        {
            var msg = ScriptMqttMessage.FromApplicationMessage(contextMessage);
            msg.PayloadBytes = payload;
            return msg;
        }

        return new ScriptMqttMessage
        {
            PayloadBytes = payload
        };
    }
}
