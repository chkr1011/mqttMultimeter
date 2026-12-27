using System.Collections.Concurrent;
using System.Globalization;

namespace mqttMultimeter.Services.Scripting;

public interface IScriptSessionStore
{
    event EventHandler? Changed;

    int Count { get; }

    object? Get(string key, object? defaultValue = null);

    void Set(string key, object? value);

    double Increment(string key, double delta = 1.0);

    bool Remove(string key);

    bool Has(string key);

    string[] Keys();

    void Clear();
}

public sealed class ScriptSessionStore : IScriptSessionStore
{
    readonly ConcurrentDictionary<string, object?> _values = new(StringComparer.Ordinal);

    public event EventHandler? Changed;

    public int Count => _values.Count;

    public object? Get(string key, object? defaultValue = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        return _values.TryGetValue(key, out var value) ? value : defaultValue;
    }

    public void Set(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        _values[key] = JsClrValueConverter.SanitizeForStore(value);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public double Increment(string key, double delta = 1.0)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        var updated = _values.AddOrUpdate(
            key,
            _ => delta,
            (_, existing) => ToDoubleOrZero(existing) + delta);

        Changed?.Invoke(this, EventArgs.Empty);
        return Convert.ToDouble(updated, CultureInfo.InvariantCulture);
    }

    public bool Remove(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        var removed = _values.TryRemove(key, out _);
        if (removed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    public bool Has(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        return _values.ContainsKey(key);
    }

    public string[] Keys()
    {
        return [.. _values.Keys.OrderBy(k => k, StringComparer.Ordinal)];
    }

    public void Clear()
    {
        if (_values.IsEmpty)
        {
            return;
        }

        _values.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    static double ToDoubleOrZero(object? value)
    {
        if (value is null)
        {
            return 0d;
        }

        try
        {
            return Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch
        {
            return 0d;
        }
    }
}
