using System.Text;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Interop;

namespace mqttMultimeter.Services.Scripting.Engine;

internal static class JsMessageObjectMapper
{
    public static JsObject BuildJsMessageObject(Jint.Engine engine, ScriptMqttMessage message)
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

    public static ScriptMqttMessage CloneMessage(ScriptMqttMessage source)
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

    public static bool LooksLikeMessageEnvelope(ObjectInstance obj)
    {
        return obj.HasProperty("topic") ||
               obj.HasProperty("payload") ||
               obj.HasProperty("bytes") ||
               obj.HasProperty("userProperties") ||
               obj.HasProperty("qos") ||
               obj.HasProperty("retain");
    }

    public static void ApplyJsObjectMutationsToMessage(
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
            target.CorrelationData = cdVal.IsNull() || cdVal.IsUndefined()
                ? null
                : JsClrValueConverter.ConvertPayloadToBytes(cdVal, out _);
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

    public static IReadOnlyList<ScriptPublishRequest> ExtractReplyRequests(JsValue resolvedValue, ScriptMqttMessage incomingMessage)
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

    public static ScriptPublishRequest BuildPublishRequest(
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

    public static ScriptPublishOverrides ParsePublishOverrides(ObjectInstance options)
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
}
