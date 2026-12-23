using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace mqttMultimeter.Services.State;

public interface IStateService
{
    event EventHandler<SavingStateEventArgs>? Saving;

    List<string> DamagedFiles { get; }

    bool HasDataNotToSave { get; }

    void Set<TData>(string key, TData? data);

    bool TryGet<TData>(string key, out TData? data);

    Task Write();
}
