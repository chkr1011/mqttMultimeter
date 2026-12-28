using System.Collections.Concurrent;

namespace mqttMultimeter.Services.Scripting;

internal sealed class SelfEchoRateGuard(int maxTriggersPerSecond, TimeSpan selfEchoWindow)
{
    readonly ConcurrentDictionary<EchoFingerprint, long> _recentOutgoingEchoes = new();
    readonly long _selfEchoWindowMs = (long)selfEchoWindow.TotalMilliseconds;

    long _rateWindowSecond;
    int _rateWindowCount;

    public void RecordOutgoingEcho(string topic, byte[] payload)
    {
        PruneExpiredEchoes();
        var fp = new EchoFingerprint(topic, ComputeFastHash(payload), payload.Length);
        _recentOutgoingEchoes[fp] = Environment.TickCount64 + _selfEchoWindowMs;
    }

    public bool ConsumeIfRecentSelfEcho(string topic, byte[] payload)
    {
        if (_recentOutgoingEchoes.IsEmpty)
        {
            return false;
        }

        var fp = new EchoFingerprint(topic, ComputeFastHash(payload), payload.Length);
        if (_recentOutgoingEchoes.TryRemove(fp, out var expiresAt))
        {
            return Environment.TickCount64 <= expiresAt;
        }

        return false;
    }

    public bool TryAcquireRateSlot()
    {
        var currentSecond = Environment.TickCount64 / 1000;
        var window = Interlocked.Read(ref _rateWindowSecond);
        if (window != currentSecond)
        {
            Interlocked.Exchange(ref _rateWindowSecond, currentSecond);
            Interlocked.Exchange(ref _rateWindowCount, 1);
            return true;
        }

        return Interlocked.Increment(ref _rateWindowCount) <= maxTriggersPerSecond;
    }

    public void Clear()
    {
        _recentOutgoingEchoes.Clear();
    }

    void PruneExpiredEchoes()
    {
        if (_recentOutgoingEchoes.Count < 64)
        {
            return;
        }

        var now = Environment.TickCount64;
        foreach (var kvp in _recentOutgoingEchoes)
        {
            if (kvp.Value < now)
            {
                _recentOutgoingEchoes.TryRemove(kvp.Key, out _);
            }
        }
    }

    static int ComputeFastHash(byte[] bytes)
    {
        var hash = new HashCode();
        hash.AddBytes(bytes);
        return hash.ToHashCode();
    }

    readonly record struct EchoFingerprint(string Topic, int PayloadHash, int Length);
}
