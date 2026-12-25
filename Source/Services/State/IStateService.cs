using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace mqttMultimeter.Services.State;

public interface IStateService
{
    event EventHandler<SavingStateEventArgs>? Saving;

    List<string> DamagedFiles { get; }

    bool HasDataNotToSave { get; }

    /// <summary>
    /// Sets and writes one key, for data which must not wait until the app closes.
    /// </summary>
    Task Save<TData>(string key, TData? data);

    void Set<TData>(string key, TData? data);

    bool TryGet<TData>(string key, out TData? data);

    Task Write();
}
