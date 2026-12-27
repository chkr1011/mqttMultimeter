using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Interop;

namespace mqttMultimeter.Services.Scripting.Engine;

internal static class JsConsoleAndStateBridge
{
    public static void Attach(
        Jint.Engine engine,
        IScriptSessionStore sessionStore,
        List<string> logs,
        Action<string>? onLogLine)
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
            var value = sessionStore.Get(key, fallback);
            return JsValue.FromObject(engine, value);
        }));
        stateObj.Set("set", new ClrFunction(engine, "set", (_, args) =>
        {
            var key = args.At(0).AsString();
            var value = args.Length > 1 ? JsClrValueConverter.ConvertJsValueToClr(args[1]) : null;
            sessionStore.Set(key, value);
            return JsValue.Undefined;
        }));
        stateObj.Set("increment", new ClrFunction(engine, "increment", (_, args) =>
        {
            var key = args.At(0).AsString();
            var delta = args.Length > 1 && args[1].IsNumber() ? args[1].AsNumber() : 1.0;
            return sessionStore.Increment(key, delta);
        }));
        var removeFn = new ClrFunction(engine, "remove", (_, args) =>
        {
            var key = args.At(0).AsString();
            return sessionStore.Remove(key);
        });
        stateObj.Set("remove", removeFn);
        stateObj.Set("delete", removeFn);
        stateObj.Set("has", new ClrFunction(engine, "has", (_, args) =>
        {
            var key = args.At(0).AsString();
            return sessionStore.Has(key);
        }));
        stateObj.Set("keys", new ClrFunction(engine, "keys", (_, _) => JsValue.FromObject(engine, sessionStore.Keys())));
        stateObj.Set("clear", new ClrFunction(engine, "clear", (_, _) =>
        {
            sessionStore.Clear();
            return JsValue.Undefined;
        }));

        engine.SetValue("state", stateObj);
    }

    public static void AppendLog(List<string> logs, Action<string>? onLogLine, string level, string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
        logs.Add(line);
        onLogLine?.Invoke(line);
    }

    static void WriteConsole(List<string> logs, Action<string>? onLogLine, string level, JsValue[] args)
    {
        var message = args.Length == 0
            ? string.Empty
            : string.Join(" ", args.Select(JsClrValueConverter.FormatConsoleValue));

        AppendLog(logs, onLogLine, level, message);
    }
}
