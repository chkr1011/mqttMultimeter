using Avalonia.Threading;

namespace mqttMultimeter.Common;

internal static class UiThreadDispatcher
{
    public static T Read<T>(Func<T> getter)
    {
        ArgumentNullException.ThrowIfNull(getter);

        if (Dispatcher.UIThread.CheckAccess())
        {
            return getter();
        }

        return Dispatcher.UIThread.InvokeAsync(getter).GetAwaiter().GetResult();
    }

    public static Task RunAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.InvokeAsync(action);
    }

    public static Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.InvokeAsync(action);
    }
}
