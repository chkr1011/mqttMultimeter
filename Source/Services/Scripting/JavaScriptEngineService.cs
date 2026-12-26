using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Jint;
using Jint.Native;
using Jint.Native.Function;
using Jint.Native.Object;
using Jint.Runtime;
using Jint.Runtime.Descriptors;
using Jint.Runtime.Interop;
using Microsoft.Extensions.Logging;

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

            AttachConsoleAndState(engine, logs, onLogLine);
            var jsMessage = BuildJsMessageObject(engine, message);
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
            AppendLog(logs, onLogLine, "ERROR", error);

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

        var workingCopy = CloneMessage(outgoingMessage);

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.HookTimeout,
                _limits.MaxHookStatements,
                CancellationToken.None);

            AttachConsoleAndState(engine, logs, onLogLine);
            var jsMessage = BuildJsMessageObject(engine, workingCopy);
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

            // Always read back any in-place mutations made to `message.*` first.
            ApplyJsObjectMutationsToMessage(jsMessage, workingCopy);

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

                    // Distinguish a message envelope `{ topic, payload, qos, ... }` from a raw JSON payload object!
                    if (LooksLikeMessageEnvelope(obj))
                    {
                        ApplyJsObjectMutationsToMessage(obj, workingCopy, referenceMessage: jsMessage);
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
            AppendLog(logs, onLogLine, "ERROR", error);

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

        var pendingAsyncOperations = 0;

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.WorkflowTimeout,
                _limits.MaxWorkflowStatements,
                effectiveToken);

            AttachConsoleAndState(engine, logs, onLogLine);
            AttachAsyncUtilities(engine, continuations.Writer, () => Interlocked.Increment(ref pendingAsyncOperations), effectiveToken);

            if (clientAdapter is not null)
            {
                var clientObject = BuildJsClientObject(
                    engine,
                    clientAdapter,
                    continuations.Writer,
                    () => Interlocked.Increment(ref pendingAsyncOperations),
                    markAsAutoResponder: false,
                    onDirectPublish: null,
                    effectiveToken);
                engine.SetValue("client", clientObject);
            }

            var tracker = AttachRootSettlementCallbacks(engine);
            var wrappedCode = WrapInAsyncFunction(code);
            engine.Execute(wrappedCode);
            var resolvedValue = await DrainAsyncPromiseAsync(
                engine,
                tracker,
                continuations.Reader,
                () => Interlocked.Decrement(ref pendingAsyncOperations),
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
            AppendLog(logs, onLogLine, "WARN", "Script execution canceled.");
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

            AppendLog(logs, onLogLine, "ERROR", error);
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

        var pendingAsyncOperations = 0;

        try
        {
            using var engine = CreateSandboxedEngine(
                _limits.HookTimeout,
                _limits.MaxHookStatements,
                effectiveToken);

            AttachConsoleAndState(engine, logs, onLogLine);
            AttachAsyncUtilities(engine, continuations.Writer, () => Interlocked.Increment(ref pendingAsyncOperations), effectiveToken);

            var jsMessage = BuildJsMessageObject(engine, incomingMessage);
            engine.SetValue("message", jsMessage);

            if (clientAdapter is not null)
            {
                var clientObject = BuildJsClientObject(
                    engine,
                    clientAdapter,
                    continuations.Writer,
                    () => Interlocked.Increment(ref pendingAsyncOperations),
                    markAsAutoResponder: true,
                    onDirectPublish: () => Interlocked.Increment(ref directPublishes),
                    effectiveToken);
                engine.SetValue("client", clientObject);
            }

            var tracker = AttachRootSettlementCallbacks(engine);
            var wrappedCode = WrapInAsyncResponderFunction(code);
            engine.Execute(wrappedCode);
            var resolvedValue = await DrainAsyncPromiseAsync(
                engine,
                tracker,
                continuations.Reader,
                () => Interlocked.Decrement(ref pendingAsyncOperations),
                effectiveToken).ConfigureAwait(false);

            var replies = ExtractReplyRequests(resolvedValue, incomingMessage);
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

            AppendLog(logs, onLogLine, "ERROR", error);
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

    Engine CreateSandboxedEngine(TimeSpan timeout, int maxStatements, CancellationToken cancellationToken)
    {
        return new Engine(options =>
        {
            options.LimitMemory(_limits.MaxMemoryBytes);
            options.LimitRecursion(_limits.MaxRecursionDepth);
            options.MaxStatements(maxStatements);
            options.TimeoutInterval(timeout);
            options.CancellationToken(cancellationToken);
            options.Strict();
        });
    }

    void AttachConsoleAndState(Engine engine, List<string> logs, Action<string>? onLogLine)
    {
        var consoleObj = new JsObject(engine);
        consoleObj.Set("log", new ClrFunction(engine, "log", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "INFO", args);
            return JsValue.Undefined;
        }));
        consoleObj.Set("info", new ClrFunction(engine, "info", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "INFO", args);
            return JsValue.Undefined;
        }));
        consoleObj.Set("warn", new ClrFunction(engine, "warn", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "WARN", args);
            return JsValue.Undefined;
        }));
        consoleObj.Set("error", new ClrFunction(engine, "error", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "ERROR", args);
            return JsValue.Undefined;
        }));
        consoleObj.Set("debug", new ClrFunction(engine, "debug", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "DEBUG", args);
            return JsValue.Undefined;
        }));

        engine.SetValue("console", consoleObj);
        engine.SetValue("log", new ClrFunction(engine, "log", (_, args) =>
        {
            WriteConsole(logs, onLogLine, "INFO", args);
            return JsValue.Undefined;
        }));

        var stateObj = new JsObject(engine);
        stateObj.Set("get", new ClrFunction(engine, "get", (_, args) =>
        {
            var key = args.At(0).AsString();
            var fallback = args.Length > 1 ? JsClrValueConverter.ConvertJsValueToClr(args[1]) : null;
            var value = _sessionStore.Get(key, fallback);
            return JsValue.FromObject(engine, value);
        }));
        stateObj.Set("set", new ClrFunction(engine, "set", (_, args) =>
        {
            var key = args.At(0).AsString();
            var value = args.Length > 1 ? JsClrValueConverter.ConvertJsValueToClr(args[1]) : null;
            _sessionStore.Set(key, value);
            return JsValue.Undefined;
        }));
        stateObj.Set("increment", new ClrFunction(engine, "increment", (_, args) =>
        {
            var key = args.At(0).AsString();
            var delta = args.Length > 1 && args[1].IsNumber() ? args[1].AsNumber() : 1.0;
            return _sessionStore.Increment(key, delta);
        }));
        var removeFn = new ClrFunction(engine, "remove", (_, args) =>
        {
            var key = args.At(0).AsString();
            return _sessionStore.Remove(key);
        });
        stateObj.Set("remove", removeFn);
        stateObj.Set("delete", removeFn);
        stateObj.Set("has", new ClrFunction(engine, "has", (_, args) =>
        {
            var key = args.At(0).AsString();
            return _sessionStore.Has(key);
        }));
        stateObj.Set("keys", new ClrFunction(engine, "keys", (_, _) => JsValue.FromObject(engine, _sessionStore.Keys())));
        stateObj.Set("clear", new ClrFunction(engine, "clear", (_, _) =>
        {
            _sessionStore.Clear();
            return JsValue.Undefined;
        }));

        engine.SetValue("state", stateObj);
    }

    static void AttachAsyncUtilities(
        Engine engine,
        ChannelWriter<Action> continuationWriter,
        Action onAsyncStarted,
        CancellationToken cancellationToken)
    {
        var delayFn = new ClrFunction(engine, "delay", (_, args) =>
        {
            var ms = args.Length > 0 && args[0].IsNumber() ? Math.Max(0, (int)args[0].AsNumber()) : 0;
            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    await Task.Delay(ms, cancellationToken).ConfigureAwait(false);
                    return JsValue.Undefined;
                });
        });

        engine.SetValue("delay", delayFn);
        engine.SetValue("sleep", delayFn);
    }

    static JsObject BuildJsClientObject(
        Engine engine,
        IScriptClientAdapter adapter,
        ChannelWriter<Action> continuationWriter,
        Action onAsyncStarted,
        bool markAsAutoResponder,
        Action? onDirectPublish,
        CancellationToken cancellationToken)
    {
        var client = new JsObject(engine);

        client.FastSetProperty(
            "isConnected",
            new GetSetPropertyDescriptor(
                new ClrFunction(engine, "get_isConnected", (_, _) => adapter.IsConnected),
                null,
                enumerable: true,
                configurable: true));

        client.FastSetProperty(
            "activeConnectionName",
            new GetSetPropertyDescriptor(
                new ClrFunction(engine, "get_activeConnectionName", (_, _) =>
                    adapter.ActiveConnectionName is { } name ? new JsString(name) : JsValue.Null),
                null,
                enumerable: true,
                configurable: true));

        client.Set("connections", new ClrFunction(engine, "connections", (_, _) =>
            JsValue.FromObject(engine, adapter.GetConnectionNames())));

        client.Set("publishItems", new ClrFunction(engine, "publishItems", (_, _) =>
            JsValue.FromObject(engine, adapter.GetPublishItemNames())));

        client.Set("subscriptionItems", new ClrFunction(engine, "subscriptionItems", (_, _) =>
            JsValue.FromObject(engine, adapter.GetSubscriptionItemNames())));

        client.Set("connect", new ClrFunction(engine, "connect", (_, args) =>
        {
            string? connectionName = null;
            var throwOnFailure = true;

            if (args.Length > 0 && !args[0].IsUndefined() && !args[0].IsNull())
            {
                connectionName = args[0].AsString();
            }

            if (args.Length > 1 && args[1].IsObject())
            {
                var opt = args[1].AsObject().Get("throwOnFailure");
                if (opt.IsBoolean())
                {
                    throwOnFailure = opt.AsBoolean();
                }
            }

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var res = await adapter.ConnectAsync(connectionName, cancellationToken).ConfigureAwait(false);
                    if (throwOnFailure && !res.IsSuccess)
                    {
                        throw new InvalidOperationException(
                            $"Connecting to '{res.ConnectionName}' failed with result '{res.ResultCode}'{(string.IsNullOrEmpty(res.ReasonString) ? string.Empty : $": {res.ReasonString}")}.");
                    }

                    return e =>
                    {
                        var obj = new JsObject(e);
                        obj.Set("isSuccess", res.IsSuccess);
                        obj.Set("connectionName", res.ConnectionName);
                        obj.Set("resultCode", res.ResultCode);
                        obj.Set("reasonString", res.ReasonString is not null ? new JsString(res.ReasonString) : JsValue.Null);
                        return obj;
                    };
                });
        }));

        client.Set("disconnect", new ClrFunction(engine, "disconnect", (_, _) =>
            ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    await adapter.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                    return _ => JsValue.Undefined;
                })));

        client.Set("publish", new ClrFunction(engine, "publish", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.publish requires a topic string as its first argument.");
            }

            var topic = args[0].AsString();
            var payloadArg = args.Length > 1 ? args[1] : JsValue.Undefined;
            var optionsArg = args.Length > 2 && args[2].IsObject() ? args[2].AsObject() : null;

            var payloadBytes = JsClrValueConverter.ConvertPayloadToBytes(payloadArg, out var serializedJson);
            var request = BuildPublishRequest(topic, payloadBytes, serializedJson, optionsArg, markAsAutoResponder);

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var res = await adapter.PublishAsync(request, cancellationToken).ConfigureAwait(false);
                    onDirectPublish?.Invoke();
                    return e => BuildJsPublishResult(e, res);
                });
        }));

        client.Set("publishItem", new ClrFunction(engine, "publishItem", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.publishItem requires a saved publish item name.");
            }

            var itemName = args[0].AsString();
            var overrides = args.Length > 1 && args[1].IsObject()
                ? ParsePublishOverrides(args[1].AsObject())
                : null;

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var res = await adapter.PublishItemAsync(itemName, overrides, cancellationToken).ConfigureAwait(false);
                    onDirectPublish?.Invoke();
                    return e => BuildJsPublishResult(e, res);
                });
        }));

        client.Set("subscribe", new ClrFunction(engine, "subscribe", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.subscribe requires a topic filter string.");
            }

            var topicFilter = args[0].AsString();
            var qos = args.Length > 1 && args[1].IsNumber() ? (int)args[1].AsNumber() : 0;

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var res = await adapter.SubscribeAsync(topicFilter, qos, cancellationToken).ConfigureAwait(false);
                    return e => BuildJsSubscribeResult(e, res);
                });
        }));

        client.Set("subscribeItem", new ClrFunction(engine, "subscribeItem", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.subscribeItem requires a saved subscription item name.");
            }

            var itemName = args[0].AsString();

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var res = await adapter.SubscribeItemAsync(itemName, cancellationToken).ConfigureAwait(false);
                    return e => BuildJsSubscribeResult(e, res);
                });
        }));

        client.Set("unsubscribe", new ClrFunction(engine, "unsubscribe", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.unsubscribe requires a topic filter string.");
            }

            var topicFilter = args[0].AsString();

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    await adapter.UnsubscribeAsync(topicFilter, cancellationToken).ConfigureAwait(false);
                    return _ => JsValue.Undefined;
                });
        }));

        client.Set("unsubscribeItem", new ClrFunction(engine, "unsubscribeItem", (_, args) =>
        {
            if (args.Length == 0 || args[0].IsUndefined() || args[0].IsNull())
            {
                throw new JavaScriptException("client.unsubscribeItem requires a saved subscription item name.");
            }

            var itemName = args[0].AsString();

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    await adapter.UnsubscribeItemAsync(itemName, cancellationToken).ConfigureAwait(false);
                    return _ => JsValue.Undefined;
                });
        }));

        client.Set("waitForMessage", new ClrFunction(engine, "waitForMessage", (_, args) =>
        {
            var topicFilter = "#";
            var timeoutMs = 10_000;
            string? payloadContains = null;

            if (args.Length > 0 && !args[0].IsUndefined() && !args[0].IsNull())
            {
                if (args[0].IsObject())
                {
                    var opts = args[0].AsObject();
                    var tf = opts.Get("topicFilter");
                    if (tf.IsString())
                    {
                        topicFilter = tf.AsString();
                    }

                    var tm = opts.Get("timeoutMs");
                    if (tm.IsNumber())
                    {
                        timeoutMs = (int)tm.AsNumber();
                    }

                    var pc = opts.Get("payloadContains");
                    if (pc.IsString())
                    {
                        payloadContains = pc.AsString();
                    }
                }
                else
                {
                    topicFilter = args[0].AsString();
                }
            }

            if (args.Length > 1 && !args[1].IsUndefined() && !args[1].IsNull())
            {
                if (args[1].IsNumber())
                {
                    timeoutMs = (int)args[1].AsNumber();
                }
                else if (args[1].IsObject())
                {
                    var opts = args[1].AsObject();
                    var tm = opts.Get("timeoutMs");
                    if (tm.IsNumber())
                    {
                        timeoutMs = (int)tm.AsNumber();
                    }

                    var pc = opts.Get("payloadContains");
                    if (pc.IsString())
                    {
                        payloadContains = pc.AsString();
                    }
                }
            }

            Func<ScriptMqttMessage, bool>? predicate = payloadContains is not null
                ? msg => msg.Payload.Contains(payloadContains, StringComparison.Ordinal)
                : null;

            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    var msg = await adapter.WaitForMessageAsync(topicFilter, timeoutMs, predicate, cancellationToken).ConfigureAwait(false);
                    return e => BuildJsMessageObject(e, msg);
                });
        }));

        client.Set("delay", new ClrFunction(engine, "delay", (_, args) =>
        {
            var ms = args.Length > 0 && args[0].IsNumber() ? Math.Max(0, (int)args[0].AsNumber()) : 0;
            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                onAsyncStarted,
                async () =>
                {
                    await Task.Delay(ms, cancellationToken).ConfigureAwait(false);
                    return _ => JsValue.Undefined;
                });
        }));

        return client;
    }

    static JsValue ScheduleTaskAsPromise(
        Engine engine,
        ChannelWriter<Action> continuationWriter,
        Action onAsyncStarted,
        Func<Task<JsValue>> asyncWork)
    {
        return ScheduleTaskAsPromise(
            engine,
            continuationWriter,
            onAsyncStarted,
            async () =>
            {
                var val = await asyncWork().ConfigureAwait(false);
                return new Func<Engine, JsValue>(_ => val);
            });
    }

    static JsValue ScheduleTaskAsPromise(
        Engine engine,
        ChannelWriter<Action> continuationWriter,
        Action onAsyncStarted,
        Func<Task<Func<Engine, JsValue>>> asyncWork)
    {
        var manualPromise = engine.Advanced.RegisterPromise();
        onAsyncStarted();

        _ = Task.Run(async () =>
        {
            try
            {
                var valueBuilder = await asyncWork().ConfigureAwait(false);
                continuationWriter.TryWrite(() =>
                {
                    var jsVal = valueBuilder(engine);
                    manualPromise.Resolve(jsVal);
                });
            }
            catch (Exception ex)
            {
                continuationWriter.TryWrite(() =>
                {
                    var errorObj = engine.Intrinsics.Error.Construct(ex.Message);
                    manualPromise.Reject(errorObj);
                });
            }
        });

        return manualPromise.Promise;
    }

    sealed class RootPromiseTracker
    {
        public bool IsSettled { get; set; }

        public bool IsRejected { get; set; }

        public JsValue Value { get; set; } = JsValue.Undefined;
    }

    static RootPromiseTracker AttachRootSettlementCallbacks(Engine engine)
    {
        var tracker = new RootPromiseTracker();
        engine.SetValue("__mqttMultimeterResolve", new ClrFunction(engine, "__mqttMultimeterResolve", (_, args) =>
        {
            tracker.Value = args.Length > 0 ? args[0] : JsValue.Undefined;
            tracker.IsSettled = true;
            return JsValue.Undefined;
        }));
        engine.SetValue("__mqttMultimeterReject", new ClrFunction(engine, "__mqttMultimeterReject", (_, args) =>
        {
            tracker.Value = args.Length > 0 ? args[0] : JsValue.Undefined;
            tracker.IsRejected = true;
            tracker.IsSettled = true;
            return JsValue.Undefined;
        }));
        return tracker;
    }

    static async Task<JsValue> DrainAsyncPromiseAsync(
        Engine engine,
        RootPromiseTracker tracker,
        ChannelReader<Action> continuationReader,
        Action onAsyncCompleted,
        CancellationToken cancellationToken)
    {
        engine.Advanced.ProcessTasks();

        while (!tracker.IsSettled)
        {
            var hasMore = await continuationReader.WaitToReadAsync(cancellationToken).ConfigureAwait(false);
            if (!hasMore)
            {
                break;
            }

            while (continuationReader.TryRead(out var continuation))
            {
                onAsyncCompleted();
                continuation();
                engine.Advanced.ProcessTasks();
            }
        }

        if (tracker.IsRejected)
        {
            var reason = tracker.Value;
            if (reason.IsObject())
            {
                var msgProp = reason.AsObject().Get("message");
                if (msgProp.IsString())
                {
                    throw new InvalidOperationException(msgProp.AsString());
                }
            }

            throw new InvalidOperationException(JsClrValueConverter.FormatConsoleValue(reason));
        }

        return tracker.Value;
    }

    static JsObject BuildJsMessageObject(Engine engine, ScriptMqttMessage message)
    {
        var obj = new JsObject(engine);
        obj.Set("topic", message.Topic);
        obj.Set("payload", message.Payload);
        obj.Set("bytes", engine.Intrinsics.Uint8Array.Construct(message.PayloadBytes));
        obj.Set("hex", message.Hex);
        obj.Set("base64", message.Base64);
        obj.Set("qos", message.Qos);
        obj.Set("retain", message.Retain);
        obj.Set("contentType", message.ContentType is not null ? new JsString(message.ContentType) : JsValue.Null);
        obj.Set("responseTopic", message.ResponseTopic is not null ? new JsString(message.ResponseTopic) : JsValue.Null);
        obj.Set(
            "correlationData",
            message.CorrelationData is { Length: > 0 }
                ? engine.Intrinsics.Uint8Array.Construct(message.CorrelationData)
                : JsValue.Null);
        obj.Set(
            "correlationDataText",
            message.CorrelationDataText is not null ? new JsString(message.CorrelationDataText) : JsValue.Null);
        obj.Set("messageExpiryInterval", message.MessageExpiryInterval);
        obj.Set("payloadFormatIndicator", message.PayloadFormatIndicator);
        obj.Set("timestamp", message.Timestamp);

        var propsObj = new JsObject(engine);
        foreach (var kvp in message.UserProperties)
        {
            propsObj.Set(kvp.Key, kvp.Value);
        }

        obj.Set("userProperties", propsObj);

        obj.Set("text", new ClrFunction(engine, "text", (_, _) =>
        {
            var currentPayload = obj.Get("payload");
            return currentPayload.IsString() ? currentPayload : new JsString(message.Payload);
        }));

        obj.Set("json", new ClrFunction(engine, "json", (_, _) =>
        {
            var currentPayload = obj.Get("payload");
            var rawJson = currentPayload.IsString() ? currentPayload.AsString() : message.Payload;
            var parsed = JsClrValueConverter.ParseJsonToClr(rawJson);
            return JsValue.FromObject(engine, parsed);
        }));

        return obj;
    }

    static JsObject BuildJsPublishResult(Engine engine, ScriptPublishResult res)
    {
        var obj = new JsObject(engine);
        obj.Set("isSuccess", res.IsSuccess);
        obj.Set("reasonCode", res.ReasonCode);
        obj.Set("reasonString", res.ReasonString is not null ? new JsString(res.ReasonString) : JsValue.Null);
        obj.Set("packetIdentifier", res.PacketIdentifier.HasValue ? (int)res.PacketIdentifier.Value : JsValue.Null);
        return obj;
    }

    static JsObject BuildJsSubscribeResult(Engine engine, ScriptSubscribeResult res)
    {
        var obj = new JsObject(engine);
        obj.Set("isSuccess", res.IsSuccess);
        obj.Set("topicFilter", res.TopicFilter);
        obj.Set("resultCode", res.ResultCode);
        obj.Set("reasonString", res.ReasonString is not null ? new JsString(res.ReasonString) : JsValue.Null);
        return obj;
    }

    static ScriptPublishRequest BuildPublishRequest(
        string topic,
        byte[] payloadBytes,
        bool serializedJson,
        ObjectInstance? options,
        bool markAsAutoResponder)
    {
        var qos = 0;
        var retain = false;
        string? contentType = serializedJson ? "application/json" : null;
        string? responseTopic = null;
        byte[]? correlationData = null;
        uint expiry = 0;
        var formatIndicator = 0;
        Dictionary<string, string>? userProps = null;

        if (options is not null)
        {
            var qosVal = options.Get("qos");
            if (qosVal.IsNumber())
            {
                qos = (int)qosVal.AsNumber();
            }

            var retainVal = options.Get("retain");
            if (retainVal.IsBoolean())
            {
                retain = retainVal.AsBoolean();
            }

            var ctVal = options.Get("contentType");
            if (ctVal.IsString())
            {
                contentType = ctVal.AsString();
            }
            else if (ctVal.IsNull())
            {
                contentType = null;
            }

            var rtVal = options.Get("responseTopic");
            if (rtVal.IsString())
            {
                responseTopic = rtVal.AsString();
            }

            var cdVal = options.Get("correlationData");
            if (!cdVal.IsUndefined() && !cdVal.IsNull())
            {
                correlationData = JsClrValueConverter.ConvertPayloadToBytes(cdVal, out _);
            }

            var expVal = options.Get("messageExpiryInterval");
            if (expVal.IsNumber() && expVal.AsNumber() >= 0)
            {
                expiry = (uint)expVal.AsNumber();
            }

            var pfiVal = options.Get("payloadFormatIndicator");
            if (pfiVal.IsNumber())
            {
                formatIndicator = (int)pfiVal.AsNumber();
            }

            var upVal = options.Get("userProperties");
            if (upVal.IsObject())
            {
                userProps = ExtractUserProperties(upVal.AsObject());
            }
        }

        return new ScriptPublishRequest
        {
            Topic = topic,
            PayloadBytes = payloadBytes,
            Qos = qos,
            Retain = retain,
            ContentType = contentType,
            ResponseTopic = responseTopic,
            CorrelationData = correlationData,
            MessageExpiryInterval = expiry,
            PayloadFormatIndicator = formatIndicator,
            UserProperties = userProps,
            MarkAsAutoResponder = markAsAutoResponder
        };
    }

    static ScriptPublishOverrides ParsePublishOverrides(ObjectInstance options)
    {
        string? topic = null;
        byte[]? payloadBytes = null;
        int? qos = null;
        bool? retain = null;
        string? contentType = null;
        string? responseTopic = null;
        byte[]? correlationData = null;
        Dictionary<string, string>? userProps = null;

        if (options.HasProperty("topic") && options.Get("topic") is { } t && t.IsString())
        {
            topic = t.AsString();
        }

        if (options.HasProperty("payload"))
        {
            var p = options.Get("payload");
            if (!p.IsUndefined())
            {
                payloadBytes = JsClrValueConverter.ConvertPayloadToBytes(p, out _);
            }
        }

        if (options.HasProperty("qos") && options.Get("qos") is { } q && q.IsNumber())
        {
            qos = (int)q.AsNumber();
        }

        if (options.HasProperty("retain") && options.Get("retain") is { } r && r.IsBoolean())
        {
            retain = r.AsBoolean();
        }

        if (options.HasProperty("contentType") && options.Get("contentType") is { } ct && ct.IsString())
        {
            contentType = ct.AsString();
        }

        if (options.HasProperty("responseTopic") && options.Get("responseTopic") is { } rt && rt.IsString())
        {
            responseTopic = rt.AsString();
        }

        if (options.HasProperty("correlationData"))
        {
            var cd = options.Get("correlationData");
            if (!cd.IsUndefined() && !cd.IsNull())
            {
                correlationData = JsClrValueConverter.ConvertPayloadToBytes(cd, out _);
            }
        }

        if (options.HasProperty("userProperties") && options.Get("userProperties") is { } up && up.IsObject())
        {
            userProps = ExtractUserProperties(up.AsObject());
        }

        return new ScriptPublishOverrides
        {
            Topic = topic,
            PayloadBytes = payloadBytes,
            Qos = qos,
            Retain = retain,
            ContentType = contentType,
            ResponseTopic = responseTopic,
            CorrelationData = correlationData,
            UserProperties = userProps
        };
    }

    static JsValue EvaluateHookBody(Engine engine, string code, JsObject jsMessage, string[] fallbackFunctionNames)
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

        // Support named entry-point functions (e.g. `function decode(message) { ... }`) defined at top level:
        // Re-evaluate directly in global scope only if top-level IIFE returned undefined and code defines one of the fallback names.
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

    static IReadOnlyList<ScriptPublishRequest> ExtractReplyRequests(JsValue resolvedValue, ScriptMqttMessage incomingMessage)
    {
        if (resolvedValue.IsUndefined() || resolvedValue.IsNull() || (resolvedValue.IsBoolean() && !resolvedValue.AsBoolean()))
        {
            return [];
        }

        var replies = new List<ScriptPublishRequest>();
        if (resolvedValue.IsArray())
        {
            var array = resolvedValue.AsArray();
            for (uint i = 0; i < array.Length; i++)
            {
                var element = array.Get(i);
                if (TryBuildReplyRequest(element, incomingMessage, out var req))
                {
                    replies.Add(req);
                }
            }
        }
        else if (TryBuildReplyRequest(resolvedValue, incomingMessage, out var singleReply))
        {
            replies.Add(singleReply);
        }

        return replies;
    }

    static bool TryBuildReplyRequest(JsValue value, ScriptMqttMessage incomingMessage, out ScriptPublishRequest request)
    {
        if (value.IsObject() && !value.IsUint8Array())
        {
            var obj = value.AsObject();
            var topicVal = obj.Get("topic");
            var topic = topicVal.IsString() && !string.IsNullOrWhiteSpace(topicVal.AsString())
                ? topicVal.AsString()
                : incomingMessage.ResponseTopic;

            if (string.IsNullOrWhiteSpace(topic))
            {
                request = null!;
                return false;
            }

            var payloadVal = obj.HasProperty("payload") ? obj.Get("payload") : JsValue.Undefined;
            if (payloadVal.IsUndefined() && obj.HasProperty("bytes"))
            {
                payloadVal = obj.Get("bytes");
            }

            var payloadBytes = JsClrValueConverter.ConvertPayloadToBytes(payloadVal, out var serializedJson);
            request = BuildPublishRequest(topic, payloadBytes, serializedJson, obj, markAsAutoResponder: true);

            // Preserve MQTT 5.0 CorrelationData automatically when replying to ResponseTopic unless explicitly overridden.
            if (request.CorrelationData is null &&
                incomingMessage.CorrelationData is { Length: > 0 } &&
                string.Equals(topic, incomingMessage.ResponseTopic, StringComparison.Ordinal))
            {
                request = new ScriptPublishRequest
                {
                    Topic = request.Topic,
                    PayloadBytes = request.PayloadBytes,
                    Qos = request.Qos,
                    Retain = request.Retain,
                    ContentType = request.ContentType,
                    ResponseTopic = request.ResponseTopic,
                    CorrelationData = incomingMessage.CorrelationData.ToArray(),
                    MessageExpiryInterval = request.MessageExpiryInterval,
                    PayloadFormatIndicator = request.PayloadFormatIndicator,
                    UserProperties = request.UserProperties,
                    MarkAsAutoResponder = true
                };
            }

            return true;
        }

        // If the script returned a plain string/primitive/Uint8Array AND the incoming message carries MQTT 5.0 ResponseTopic, reply straight to ResponseTopic!
        if (!string.IsNullOrWhiteSpace(incomingMessage.ResponseTopic))
        {
            var payloadBytes = JsClrValueConverter.ConvertPayloadToBytes(value, out var serializedJson);
            request = new ScriptPublishRequest
            {
                Topic = incomingMessage.ResponseTopic,
                PayloadBytes = payloadBytes,
                ContentType = serializedJson ? "application/json" : null,
                CorrelationData = incomingMessage.CorrelationData?.ToArray(),
                MarkAsAutoResponder = true
            };
            return true;
        }

        request = null!;
        return false;
    }

    static bool LooksLikeMessageEnvelope(ObjectInstance obj)
    {
        return obj.HasProperty("topic") ||
               obj.HasProperty("payload") ||
               obj.HasProperty("bytes") ||
               obj.HasProperty("userProperties") ||
               obj.HasProperty("qos") ||
               obj.HasProperty("retain");
    }

    static void ApplyJsObjectMutationsToMessage(
        ObjectInstance obj,
        ScriptMqttMessage target,
        ObjectInstance? referenceMessage = null)
    {
        var originalPayloadString = target.Payload;

        if (obj.HasProperty("topic") && obj.Get("topic") is { } topicVal && topicVal.IsString())
        {
            target.Topic = topicVal.AsString();
        }

        var bytesModified = false;
        if (obj.HasProperty("bytes"))
        {
            var bytesVal = obj.Get("bytes");
            if (!bytesVal.IsUndefined() && !bytesVal.IsNull())
            {
                var candidateBytes = JsClrValueConverter.ConvertPayloadToBytes(bytesVal, out _);
                if (!candidateBytes.AsSpan().SequenceEqual(target.PayloadBytes))
                {
                    target.PayloadBytes = candidateBytes;
                    bytesModified = true;
                }
            }
        }

        if (!bytesModified && obj.HasProperty("payload"))
        {
            var payloadVal = obj.Get("payload");
            if (!payloadVal.IsUndefined())
            {
                if (payloadVal.IsString())
                {
                    var newText = payloadVal.AsString();
                    if (referenceMessage is not null || !string.Equals(newText, originalPayloadString, StringComparison.Ordinal))
                    {
                        target.PayloadBytes = Encoding.UTF8.GetBytes(newText);
                    }
                }
                else
                {
                    target.PayloadBytes = JsClrValueConverter.ConvertPayloadToBytes(payloadVal, out _);
                }
            }
        }

        if (obj.HasProperty("qos") && obj.Get("qos") is { } qosVal && qosVal.IsNumber())
        {
            target.Qos = (int)qosVal.AsNumber();
        }

        if (obj.HasProperty("retain") && obj.Get("retain") is { } retainVal && retainVal.IsBoolean())
        {
            target.Retain = retainVal.AsBoolean();
        }

        if (obj.HasProperty("contentType"))
        {
            var ctVal = obj.Get("contentType");
            if (ctVal.IsString())
            {
                target.ContentType = ctVal.AsString();
            }
            else if (ctVal.IsNull())
            {
                target.ContentType = null;
            }
        }

        if (obj.HasProperty("responseTopic"))
        {
            var rtVal = obj.Get("responseTopic");
            if (rtVal.IsString())
            {
                target.ResponseTopic = rtVal.AsString();
            }
            else if (rtVal.IsNull())
            {
                target.ResponseTopic = null;
            }
        }

        if (obj.HasProperty("correlationData"))
        {
            var cdVal = obj.Get("correlationData");
            if (cdVal.IsNull() || cdVal.IsUndefined())
            {
                target.CorrelationData = null;
            }
            else
            {
                target.CorrelationData = JsClrValueConverter.ConvertPayloadToBytes(cdVal, out _);
            }
        }

        if (obj.HasProperty("messageExpiryInterval") &&
            obj.Get("messageExpiryInterval") is { } expVal &&
            expVal.IsNumber() &&
            expVal.AsNumber() >= 0)
        {
            target.MessageExpiryInterval = (uint)expVal.AsNumber();
        }

        if (obj.HasProperty("payloadFormatIndicator") &&
            obj.Get("payloadFormatIndicator") is { } pfiVal &&
            pfiVal.IsNumber())
        {
            target.PayloadFormatIndicator = (int)pfiVal.AsNumber();
        }

        if (obj.HasProperty("userProperties") && obj.Get("userProperties") is { } upVal && upVal.IsObject())
        {
            target.UserProperties = ExtractUserProperties(upVal.AsObject());
        }
    }

    static Dictionary<string, string> ExtractUserProperties(ObjectInstance upObj)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kvp in upObj.GetOwnProperties())
        {
            var key = kvp.Key.ToString();
            var val = upObj.Get(kvp.Key);
            if (!val.IsUndefined() && !val.IsNull())
            {
                result[key] = JsClrValueConverter.FormatConsoleValue(val);
            }
        }

        return result;
    }

    static ScriptMqttMessage CloneMessage(ScriptMqttMessage source)
    {
        return new ScriptMqttMessage
        {
            Topic = source.Topic,
            PayloadBytes = source.PayloadBytes.ToArray(),
            Qos = source.Qos,
            Retain = source.Retain,
            ContentType = source.ContentType,
            ResponseTopic = source.ResponseTopic,
            CorrelationData = source.CorrelationData?.ToArray(),
            MessageExpiryInterval = source.MessageExpiryInterval,
            PayloadFormatIndicator = source.PayloadFormatIndicator,
            UserProperties = new Dictionary<string, string>(source.UserProperties, StringComparer.Ordinal),
            Timestamp = source.Timestamp
        };
    }

    static void WriteConsole(List<string> logs, Action<string>? onLogLine, string level, JsValue[] args)
    {
        var message = args.Length == 0
            ? string.Empty
            : string.Join(" ", args.Select(JsClrValueConverter.FormatConsoleValue));

        AppendLog(logs, onLogLine, level, message);
    }

    static void AppendLog(List<string> logs, Action<string>? onLogLine, string level, string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
        logs.Add(line);
        onLogLine?.Invoke(line);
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
