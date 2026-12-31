using mqttMultimeter.Services.State;

namespace mqttMultimeter.Controls.PayloadDiff;

public sealed class PayloadDiffPreferencesState
{
    public const string Key = "PayloadDiffPreferences";

    public List<string> IgnoredFields { get; set; } = [];
}

/// <summary>
/// Shared session preferences for Payload Diff (e.g. ignored volatile JSON fields)
/// persisted via <see cref="IStateService"/> and synchronized across views using weak listeners.
/// </summary>
public static class PayloadDiffPreferences
{
    public static readonly string[] CommonVolatileFields = ["timestamp", "ts", "uptime", "seq", "last_seen"];

    static readonly Lock Gate = new();
    static readonly List<string> SharedIgnoredFields = [];
    static readonly List<WeakReference<PayloadDiffViewModel>> Listeners = [];
    static IStateService? _boundStateService;

    public static void Initialize(IStateService stateService)
    {
        ArgumentNullException.ThrowIfNull(stateService);

        lock (Gate)
        {
            if (_boundStateService is not null)
            {
                _boundStateService.Saving -= OnStateSaving;
            }

            _boundStateService = stateService;
            _boundStateService.Saving += OnStateSaving;

            SharedIgnoredFields.Clear();
            if (stateService.TryGet(PayloadDiffPreferencesState.Key, out PayloadDiffPreferencesState? saved) &&
                saved?.IgnoredFields is { Count: > 0 })
            {
                foreach (var field in saved.IgnoredFields)
                {
                    var trimmed = field?.Trim();
                    if (!string.IsNullOrEmpty(trimmed) &&
                        !SharedIgnoredFields.Any(f => string.Equals(f, trimmed, StringComparison.OrdinalIgnoreCase)))
                    {
                        SharedIgnoredFields.Add(trimmed);
                    }
                }
            }
        }

        NotifyListeners();
    }

    static void OnStateSaving(object? sender, SavingStateEventArgs e)
    {
        List<string> snapshot;
        lock (Gate)
        {
            snapshot = [.. SharedIgnoredFields];
        }

        e.StateService.Set(PayloadDiffPreferencesState.Key, new PayloadDiffPreferencesState
        {
            IgnoredFields = snapshot
        });
    }

    public static void Subscribe(PayloadDiffViewModel listener)
    {
        ArgumentNullException.ThrowIfNull(listener);

        lock (Gate)
        {
            PruneDeadListenersLocked();
            Listeners.Add(new WeakReference<PayloadDiffViewModel>(listener));
        }
    }

    public static void Unsubscribe(PayloadDiffViewModel listener)
    {
        lock (Gate)
        {
            for (var i = Listeners.Count - 1; i >= 0; i--)
            {
                if (!Listeners[i].TryGetTarget(out var target) || ReferenceEquals(target, listener))
                {
                    Listeners.RemoveAt(i);
                }
            }
        }
    }

    public static IReadOnlyList<string> GetIgnoredFields()
    {
        lock (Gate)
        {
            return [.. SharedIgnoredFields];
        }
    }

    public static bool AddIgnoredField(string field)
    {
        var trimmed = field?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return false;
        }

        lock (Gate)
        {
            if (SharedIgnoredFields.Any(f => string.Equals(f, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            SharedIgnoredFields.Add(trimmed);
        }

        NotifyListeners();
        return true;
    }

    public static bool RemoveIgnoredField(string field)
    {
        bool removed;
        lock (Gate)
        {
            var idx = SharedIgnoredFields.FindIndex(f => string.Equals(f, field, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                return false;
            }

            SharedIgnoredFields.RemoveAt(idx);
            removed = true;
        }

        if (removed)
        {
            NotifyListeners();
        }

        return removed;
    }

    public static void ClearIgnoredFields()
    {
        bool hadAny;
        lock (Gate)
        {
            hadAny = SharedIgnoredFields.Count > 0;
            SharedIgnoredFields.Clear();
        }

        if (hadAny)
        {
            NotifyListeners();
        }
    }

    static void NotifyListeners()
    {
        List<PayloadDiffViewModel> live;
        lock (Gate)
        {
            PruneDeadListenersLocked();
            live = new List<PayloadDiffViewModel>(Listeners.Count);
            foreach (var weak in Listeners)
            {
                if (weak.TryGetTarget(out var target))
                {
                    live.Add(target);
                }
            }
        }

        foreach (var target in live)
        {
            target.NotifySharedIgnoredFieldsChanged();
        }
    }

    static void PruneDeadListenersLocked()
    {
        for (var i = Listeners.Count - 1; i >= 0; i--)
        {
            if (!Listeners[i].TryGetTarget(out _))
            {
                Listeners.RemoveAt(i);
            }
        }
    }
}
