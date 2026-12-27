using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Jint;
using Jint.Native;
using Jint.Native.Function;
using Jint.Runtime;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Services.Scripting.Engine;

namespace mqttMultimeter.Services.Scripting;

public sealed class JavaScriptEngineService : IScriptEngineService
{
    readonly IScriptSessionStore _sessionStore;
    readonly ILogger<JavaScriptEngineService> _logger;
    readonly ScriptExecutionLimits _limits;

    public JavaScriptEngineService(
        IScriptSessionStore sessionStore,
        ILogger<JavaScriptEngineService> logger,
        ScriptExecutionLimits? limits = null)
    {
        _sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _limits = limits ?? ScriptExecutionLimits.Default;
    }

    public Task<ScriptExecutionResult> ExecuteWorkflowAsync(
        string code,
        IScriptClientAdapter? clientAdapter = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);

        return Task.Run(
            () => RunWorkflowLoopAsync(code, clientAdapter, onLogLine, cancellationToken),
            cancellationToken);
    }

    public ScriptDecodeResult DecodePayload(
        string code,
        ScriptMqttMessage message,
        Action<string>? onLogLine = null)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(message);

        var stopwatch = Stopwatch.StartNew();
        var logs = new List<string>();

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.HookTimeout,
                _limits.MaxHookStatements,
                CancellationToken.None);

            JsConsoleAndStateBridge.Attach(engine, _sessionStore, logs, onLogLine);
            var jsMessage = JsMessageObjectMapper.BuildJsMessageObject(engine, message);
            engine.SetValue("message", jsMessage);

            var result = EvaluateHookBody(engine, code, jsMessage, ["decode", "handle"]);
            stopwatch.Stop();

            if (result.IsUndefined() || result.IsNull())
            {
                return new ScriptDecodeResult
                {
                    IsSuccess = true,
                    Handled = false,
                    Duration = stopwatch.Elapsed,
                    Logs = logs
                };
            }

            if (result.IsString())
            {
                var text = result.AsString();
                return new ScriptDecodeResult
                {
                    IsSuccess = true,
                    Handled = true,
                    FormattedText = text,
                    IsJson = LooksLikeValidJson(text),
                    Duration = stopwatch.Elapsed,
                    Logs = logs
                };
            }

            var clr = JsClrValueConverter.ConvertJsValueToClr(result);
            var isStructured = clr is not (bool or int or long or double or float or decimal or byte[]);
            var formatted = JsClrValueConverter.FormatReturnValue(clr, indented: true) ?? string.Empty;

            return new ScriptDecodeResult
            {
                IsSuccess = true,
                Handled = true,
                FormattedText = formatted,
                IsJson = isStructured || LooksLikeValidJson(formatted),
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var error = FormatScriptException(ex);
            JsConsoleAndStateBridge.AppendLog(logs, onLogLine, "ERROR", error);

            return new ScriptDecodeResult
            {
                IsSuccess = false,
                Handled = false,
                ErrorMessage = error,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
    }

    public ScriptPreProcessResult PreProcessPublish(
        string code,
        ScriptMqttMessage outgoingMessage,
        Action<string>? onLogLine = null)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(outgoingMessage);

        var stopwatch = Stopwatch.StartNew();
        var logs = new List<string>();
        var workingCopy = JsMessageObjectMapper.CloneMessage(outgoingMessage);

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.HookTimeout,
                _limits.MaxHookStatements,
                CancellationToken.None);

            JsConsoleAndStateBridge.Attach(engine, _sessionStore, logs, onLogLine);
            var jsMessage = JsMessageObjectMapper.BuildJsMessageObject(engine, workingCopy);
            engine.SetValue("message", jsMessage);

            var result = EvaluateHookBody(engine, code, jsMessage, ["prePublish", "transform", "handle"]);
            stopwatch.Stop();

            if (result.IsBoolean() && !result.AsBoolean())
            {
                return new ScriptPreProcessResult
                {
                    IsSuccess = true,
                    IsCanceled = true,
                    Message = workingCopy,
                    Duration = stopwatch.Elapsed,
                    Logs = logs
                };
            }

            JsMessageObjectMapper.ApplyJsObjectMutationsToMessage(jsMessage, workingCopy);

            if (!result.IsUndefined() && !result.IsNull())
            {
                if (result.IsObject() && !result.IsUint8Array() && !result.IsArray())
                {
                    var obj = result.AsObject();
                    var cancelProp = obj.Get("cancel");
                    if (cancelProp.IsBoolean() && cancelProp.AsBoolean())
                    {
                        return new ScriptPreProcessResult
                        {
                            IsSuccess = true,
                            IsCanceled = true,
                            Message = workingCopy,
                            Duration = stopwatch.Elapsed,
                            Logs = logs
                        };
                    }

                    if (JsMessageObjectMapper.LooksLikeMessageEnvelope(obj))
                    {
                        JsMessageObjectMapper.ApplyJsObjectMutationsToMessage(obj, workingCopy, referenceMessage: jsMessage);
                    }
                    else
                    {
                        workingCopy.PayloadBytes = JsClrValueConverter.ConvertPayloadToBytes(result, out _);
                    }
                }
                else
                {
                    workingCopy.PayloadBytes = JsClrValueConverter.ConvertPayloadToBytes(result, out _);
                }
            }

            return new ScriptPreProcessResult
            {
                IsSuccess = true,
                IsCanceled = false,
                Message = workingCopy,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var error = FormatScriptException(ex);
            JsConsoleAndStateBridge.AppendLog(logs, onLogLine, "ERROR", error);

            return new ScriptPreProcessResult
            {
                IsSuccess = false,
                IsCanceled = false,
                Message = outgoingMessage,
                ErrorMessage = error,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
    }

    public Task<ScriptAutoResponderResult> ExecuteAutoResponderAsync(
        string code,
        ScriptMqttMessage incomingMessage,
        IScriptClientAdapter? clientAdapter = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(incomingMessage);

        return Task.Run(
            () => RunAutoResponderLoopAsync(code, incomingMessage, clientAdapter, onLogLine, cancellationToken),
            cancellationToken);
    }

    async Task<ScriptExecutionResult> RunWorkflowLoopAsync(
        string code,
        IScriptClientAdapter? clientAdapter,
        Action<string>? onLogLine,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var logs = new List<string>();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_limits.WorkflowTimeout);
        var effectiveToken = timeoutCts.Token;

        var continuations = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.WorkflowTimeout,
                _limits.MaxWorkflowStatements,
                effectiveToken);

            JsConsoleAndStateBridge.Attach(engine, _sessionStore, logs, onLogLine);
            JsAsyncPromiseScheduler.AttachAsyncUtilities(engine, continuations.Writer, effectiveToken);

            if (clientAdapter is not null)
            {
                var clientObject = JsClientObjectBuilder.Build(
                    engine,
                    clientAdapter,
                    continuations.Writer,
                    markAsAutoResponder: false,
                    onDirectPublish: null,
                    effectiveToken);
                engine.SetValue("client", clientObject);
            }

            var tracker = JsAsyncPromiseScheduler.AttachRootSettlementCallbacks(engine);
            var wrappedCode = WrapInAsyncFunction(code);
            engine.Execute(wrappedCode);
            var resolvedValue = await JsAsyncPromiseScheduler.DrainAsyncPromiseAsync(
                engine,
                tracker,
                continuations.Reader,
                effectiveToken).ConfigureAwait(false);

            stopwatch.Stop();

            var clrResult = JsClrValueConverter.ConvertJsValueToClr(resolvedValue);
            return new ScriptExecutionResult
            {
                IsSuccess = true,
                ReturnValue = clrResult,
                FormattedReturnValue = JsClrValueConverter.FormatReturnValue(clrResult, indented: true),
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            JsConsoleAndStateBridge.AppendLog(logs, onLogLine, "WARN", "Script execution canceled.");
            return new ScriptExecutionResult
            {
                IsSuccess = false,
                IsCanceled = true,
                ErrorMessage = "Script execution was canceled.",
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var isTimeout = timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            var error = isTimeout
                ? $"Script execution timed out after {_limits.WorkflowTimeout.TotalSeconds:0.#} s."
                : FormatScriptException(ex);

            JsConsoleAndStateBridge.AppendLog(logs, onLogLine, "ERROR", error);
            _logger.LogWarning(ex, "Workflow script execution failed.");

            return new ScriptExecutionResult
            {
                IsSuccess = false,
                IsCanceled = false,
                ErrorMessage = error,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
    }

    async Task<ScriptAutoResponderResult> RunAutoResponderLoopAsync(
        string code,
        ScriptMqttMessage incomingMessage,
        IScriptClientAdapter? clientAdapter,
        Action<string>? onLogLine,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var logs = new List<string>();
        var directPublishes = 0;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_limits.HookTimeout);
        var effectiveToken = timeoutCts.Token;

        var continuations = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.HookTimeout,
                _limits.MaxHookStatements,
                effectiveToken);

            JsConsoleAndStateBridge.Attach(engine, _sessionStore, logs, onLogLine);
            JsAsyncPromiseScheduler.AttachAsyncUtilities(engine, continuations.Writer, effectiveToken);

            var jsMessage = JsMessageObjectMapper.BuildJsMessageObject(engine, incomingMessage);
            engine.SetValue("message", jsMessage);

            if (clientAdapter is not null)
            {
                var clientObject = JsClientObjectBuilder.Build(
                    engine,
                    clientAdapter,
                    continuations.Writer,
                    markAsAutoResponder: true,
                    onDirectPublish: () => Interlocked.Increment(ref directPublishes),
                    effectiveToken);
                engine.SetValue("client", clientObject);
            }

            var tracker = JsAsyncPromiseScheduler.AttachRootSettlementCallbacks(engine);
            var wrappedCode = WrapInAsyncResponderFunction(code);
            engine.Execute(wrappedCode);
            var resolvedValue = await JsAsyncPromiseScheduler.DrainAsyncPromiseAsync(
                engine,
                tracker,
                continuations.Reader,
                effectiveToken).ConfigureAwait(false);

            var replies = JsMessageObjectMapper.ExtractReplyRequests(resolvedValue, incomingMessage);
            stopwatch.Stop();

            return new ScriptAutoResponderResult
            {
                IsSuccess = true,
                Replies = replies,
                DirectPublishCount = directPublishes,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var isTimeout = timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            var error = isTimeout
                ? $"Auto-responder script timed out after {_limits.HookTimeout.TotalSeconds:0.#} s."
                : FormatScriptException(ex);

            JsConsoleAndStateBridge.AppendLog(logs, onLogLine, "ERROR", error);
            _logger.LogWarning(ex, "Auto-responder script execution failed.");

            return new ScriptAutoResponderResult
            {
                IsSuccess = false,
                DirectPublishCount = directPublishes,
                ErrorMessage = error,
                Duration = stopwatch.Elapsed,
                Logs = logs
            };
        }
    }

    Jint.Engine CreateSandboxedEngine(TimeSpan timeout, int maxStatements, CancellationToken cancellationToken)
    {
        return new Jint.Engine(options =>
        {
            options.LimitMemory(_limits.MaxMemoryBytes);
            options.LimitRecursion(_limits.MaxRecursionDepth);
            options.MaxStatements(maxStatements);
            options.TimeoutInterval(timeout);
            options.CancellationToken(cancellationToken);
            options.Strict();
        });
    }

    static JsValue EvaluateHookBody(Jint.Engine engine, string code, JsObject jsMessage, string[] fallbackFunctionNames)
    {
        var wrapped = $$"""
            (() => {
            {{code}}
            })()
            """;

        var result = engine.Evaluate(wrapped);
        if (!result.IsUndefined())
        {
            return result;
        }

        foreach (var fnName in fallbackFunctionNames)
        {
            if (code.Contains(fnName, StringComparison.Ordinal))
            {
                engine.Execute(code);
                var fn = engine.GetValue(fnName);
                if (fn is Function)
                {
                    return engine.Invoke(fn, jsMessage);
                }

                break;
            }
        }

        return JsValue.Undefined;
    }

    static string WrapInAsyncFunction(string code)
    {
        return $$"""
            (async () => {
            {{code}}
            })().then(__mqttMultimeterResolve, __mqttMultimeterReject);
            """;
    }

    static string WrapInAsyncResponderFunction(string code)
    {
        return $$"""
            (async () => {
            {{code}}
            if (typeof respond === "function") { return await respond(message); }
            if (typeof onMessage === "function") { return await onMessage(message); }
            })().then(__mqttMultimeterResolve, __mqttMultimeterReject);
            """;
    }

    static bool LooksLikeValidJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.AsSpan().Trim();
        if ((trimmed[0] != '{' || trimmed[^1] != '}') && (trimmed[0] != '[' || trimmed[^1] != ']'))
        {
            return false;
        }

        try
        {
            using var _ = JsonDocument.Parse(text);
            return true;
        }
        catch
        {
            return false;
        }
    }

    static string FormatScriptException(Exception exception)
    {
        if (exception is JavaScriptException jsEx)
        {
            var line = Math.Max(1, jsEx.Location.Start.Line - 1);
            return $"JavaScript Error (line {line}, col {jsEx.Location.Start.Column}): {jsEx.Message}";
        }

        return exception.Message;
    }
}
