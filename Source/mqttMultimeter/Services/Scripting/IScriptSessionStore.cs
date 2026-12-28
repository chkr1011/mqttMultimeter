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
