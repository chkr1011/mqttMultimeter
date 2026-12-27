using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.State;

namespace mqttMultimeter.Tests.TestInfrastructure;

public sealed class InMemoryStateService : IStateService
{
    readonly JsonSerializerService _serializer = new();
    readonly Dictionary<string, string> _entries = new();

    public event EventHandler<SavingStateEventArgs>? Saving;

    public List<string> DamagedFiles { get; } = [];

    public bool HasDataNotToSave { get; set; }

    public Task Save<TData>(string key, TData? data)
    {
        Set(key, data);
        return Task.CompletedTask;
    }

    public void Set<TData>(string key, TData? data)
    {
        _entries[key] = _serializer.SerializeToString(data);
    }

    public bool TryGet<TData>(string key, out TData? data)
    {
        if (!_entries.TryGetValue(key, out var json))
        {
            data = default;
            return false;
        }

        data = _serializer.Deserialize<TData>(json);
        return true;
    }

    public Task Write()
    {
        Saving?.Invoke(this, new SavingStateEventArgs(this));
        return Task.CompletedTask;
    }
}
