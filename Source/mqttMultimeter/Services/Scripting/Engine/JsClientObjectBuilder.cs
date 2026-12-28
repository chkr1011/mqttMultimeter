using System.Threading.Channels;
using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Descriptors;
using Jint.Runtime.Interop;

namespace mqttMultimeter.Services.Scripting.Engine;

internal static class JsClientObjectBuilder
{
    public static JsObject Build(
        Jint.Engine engine,
        IScriptClientAdapter adapter,
        ChannelWriter<Action> continuationWriter,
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

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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
            JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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
            var request = JsMessageObjectMapper.BuildPublishRequest(topic, payloadBytes, serializedJson, optionsArg, markAsAutoResponder);

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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
                ? JsMessageObjectMapper.ParsePublishOverrides(args[1].AsObject())
                : null;

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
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
                    if (opts.Get("topicFilter") is { } tf && tf.IsString())
                    {
                        topicFilter = tf.AsString();
                    }

                    if (opts.Get("timeoutMs") is { } tm && tm.IsNumber())
                    {
                        timeoutMs = (int)tm.AsNumber();
                    }

                    if (opts.Get("payloadContains") is { } pc && pc.IsString())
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
                    if (opts.Get("timeoutMs") is { } tm && tm.IsNumber())
                    {
                        timeoutMs = (int)tm.AsNumber();
                    }

                    if (opts.Get("payloadContains") is { } pc && pc.IsString())
                    {
                        payloadContains = pc.AsString();
                    }
                }
            }

            Func<ScriptMqttMessage, bool>? predicate = payloadContains is not null
                ? msg => msg.Payload.Contains(payloadContains, StringComparison.Ordinal)
                : null;

            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                async () =>
                {
                    var msg = await adapter.WaitForMessageAsync(topicFilter, timeoutMs, predicate, cancellationToken).ConfigureAwait(false);
                    return e => JsMessageObjectMapper.BuildJsMessageObject(e, msg);
                });
        }));

        client.Set("delay", new ClrFunction(engine, "delay", (_, args) =>
        {
            var ms = args.Length > 0 && args[0].IsNumber() ? Math.Max(0, (int)args[0].AsNumber()) : 0;
            return JsAsyncPromiseScheduler.ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                async () =>
                {
                    await Task.Delay(ms, cancellationToken).ConfigureAwait(false);
                    return _ => JsValue.Undefined;
                });
        }));

        return client;
    }

    static JsObject BuildJsPublishResult(Jint.Engine engine, ScriptPublishResult res)
    {
        var obj = new JsObject(engine);
        obj.Set("isSuccess", res.IsSuccess);
        obj.Set("reasonCode", res.ReasonCode);
        obj.Set("reasonString", res.ReasonString is not null ? new JsString(res.ReasonString) : JsValue.Null);
        obj.Set("packetIdentifier", res.PacketIdentifier.HasValue ? (int)res.PacketIdentifier.Value : JsValue.Null);
        return obj;
    }

    static JsObject BuildJsSubscribeResult(Jint.Engine engine, ScriptSubscribeResult res)
    {
        var obj = new JsObject(engine);
        obj.Set("isSuccess", res.IsSuccess);
        obj.Set("topicFilter", res.TopicFilter);
        obj.Set("resultCode", res.ResultCode);
        obj.Set("reasonString", res.ReasonString is not null ? new JsString(res.ReasonString) : JsValue.Null);
        return obj;
    }
}
