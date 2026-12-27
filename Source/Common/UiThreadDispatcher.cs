using Avalonia;
using Avalonia.Threading;

namespace mqttMultimeter.Common;

internal static class UiThreadDispatcher
{
    public static T Read<T>(Func<T> getter)
    {
        ArgumentNullException.ThrowIfNull(getter);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            return getter();
        }

        return Dispatcher.UIThread.Invoke(getter);
    }

    public static Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }

    public static Task RunAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.InvokeAsync(action);
    }

    public static Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return Dispatcher.UIThread.InvokeAsync(action);
    }
}
