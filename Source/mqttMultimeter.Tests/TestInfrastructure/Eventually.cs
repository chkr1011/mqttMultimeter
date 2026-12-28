using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace mqttMultimeter.Tests.TestInfrastructure;

public static class Eventually
{
    public static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 1500, int pollIntervalMs = 10)
    {
        var stopwatch = Stopwatch.StartNew();

        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds >= timeoutMs)
            {
                return;
            }

            await Task.Delay(pollIntervalMs);
        }
    }
}
