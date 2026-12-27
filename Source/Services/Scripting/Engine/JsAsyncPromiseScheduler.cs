using System.Threading.Channels;
using Jint;
using Jint.Native;
using Jint.Runtime.Interop;

namespace mqttMultimeter.Services.Scripting.Engine;

internal sealed class RootPromiseTracker
{
    public bool IsSettled { get; set; }

    public bool IsRejected { get; set; }

    public JsValue Value { get; set; } = JsValue.Undefined;
}

internal static class JsAsyncPromiseScheduler
{
    public static void AttachAsyncUtilities(
        Jint.Engine engine,
        ChannelWriter<Action> continuationWriter,
        CancellationToken cancellationToken)
    {
        var delayFn = new ClrFunction(engine, "delay", (_, args) =>
        {
            var ms = args.Length > 0 && args[0].IsNumber() ? Math.Max(0, (int)args[0].AsNumber()) : 0;
            return ScheduleTaskAsPromise(
                engine,
                continuationWriter,
                async () =>
                {
                    await Task.Delay(ms, cancellationToken).ConfigureAwait(false);
                    return JsValue.Undefined;
                });
        });

        engine.SetValue("delay", delayFn);
        engine.SetValue("sleep", delayFn);
    }

    public static JsValue ScheduleTaskAsPromise(
        Jint.Engine engine,
        ChannelWriter<Action> continuationWriter,
        Func<Task<JsValue>> asyncWork)
    {
        return ScheduleTaskAsPromise(
            engine,
            continuationWriter,
            async () =>
            {
                var val = await asyncWork().ConfigureAwait(false);
                return new Func<Jint.Engine, JsValue>(_ => val);
            });
    }

    public static JsValue ScheduleTaskAsPromise(
        Jint.Engine engine,
        ChannelWriter<Action> continuationWriter,
        Func<Task<Func<Jint.Engine, JsValue>>> asyncWork)
    {
        var manualPromise = engine.Advanced.RegisterPromise();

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

    public static RootPromiseTracker AttachRootSettlementCallbacks(Jint.Engine engine)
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

    public static async Task<JsValue> DrainAsyncPromiseAsync(
        Jint.Engine engine,
        RootPromiseTracker tracker,
        ChannelReader<Action> continuationReader,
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
}
