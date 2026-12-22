using System;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Logging;

/// <param name="getLogger">The handler is created before the app and its log.</param>
public class LogObserverExceptionHandler(Func<ILogger?> getLogger) : IObserver<Exception>
{
    public void OnNext(Exception value)
    {
        if (Debugger.IsAttached)
            Debugger.Break();

        getLogger()?.LogError(value, "Unhandled error in an observable");
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            throw value;
        });
    }

    public void OnError(Exception error)
    {
        if (Debugger.IsAttached)
            Debugger.Break();
        
        getLogger()?.LogError(error, "Unhandled error in an observable");

        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            throw error;
        });
    }

    public void OnCompleted()
    {
        // Normal terminal signal of the exception stream - nothing to report.
    }
}