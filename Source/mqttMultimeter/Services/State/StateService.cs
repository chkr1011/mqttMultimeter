using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using mqttMultimeter.Services.Data;

namespace mqttMultimeter.Services.State;

public sealed class StateService : IStateService
{
    readonly JsonSerializerService _jsonSerializerService;
    readonly string? _customStateDirectory;
    readonly HashSet<string> _keysNotToWrite = [];
    readonly Dictionary<string, JsonNode?> _state = [];

    bool _isLoaded;

    public StateService(JsonSerializerService jsonSerializerService)
        : this(jsonSerializerService, null)
    {
    }

    StateService(JsonSerializerService jsonSerializerService, string? customStateDirectory)
    {
        _jsonSerializerService = jsonSerializerService ?? throw new ArgumentNullException(nameof(jsonSerializerService));
        _customStateDirectory = customStateDirectory;
    }

    public static StateService CreateForDirectory(JsonSerializerService jsonSerializerService, string stateDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDirectory);

        return new StateService(jsonSerializerService, stateDirectory);
    }

    public event EventHandler<SavingStateEventArgs>? Saving;

    public List<string> DamagedFiles { get; } = [];

    public bool HasDataNotToSave => _keysNotToWrite.Count > 0;

    public void Set<TData>(string key, TData? data)
    {
        _state[key] = _jsonSerializerService.SerializeToNode(data);
    }

    public bool TryGet<TData>(string key, out TData? data)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!_isLoaded)
        {
            Load();
        }

        data = default;

        if (!_state.TryGetValue(key, out var value))
        {
            return false;
        }

        try
        {
            if (value is null)
            {
                data = _jsonSerializerService.Deserialize<TData>(string.Empty);
            }
            else
            {
                data = _jsonSerializerService.Deserialize<TData>(value);
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
            KeepDamagedFile(key);
        }

        return false;
    }

    public async Task Write()
    {
        Saving?.Invoke(this, new SavingStateEventArgs(this));

        var stateDirectory = StateDirectoryResolver.Resolve(_customStateDirectory);

        foreach (var state in _state)
        {
            if (_keysNotToWrite.Contains(state.Key))
            {
                continue;
            }

            var path = Path.Combine(stateDirectory, state.Key + ".json");
            var json = _jsonSerializerService.SerializeToString(state.Value);
            await File.WriteAllTextAsync(path, json).ConfigureAwait(false);
        }
    }

    void Load()
    {
        try
        {
            var statePath = StateDirectoryResolver.Resolve(_customStateDirectory);
            var stateFiles = Directory.GetFiles(statePath, "*.json");

            foreach (var stateFile in stateFiles)
            {
                var json = File.ReadAllText(stateFile);
                var key = Path.GetFileNameWithoutExtension(stateFile);

                try
                {
                    _state[key] = _jsonSerializerService.Deserialize<JsonNode>(json);
                }
                catch (JsonException exception)
                {
                    Debug.WriteLine(exception);
                    KeepDamagedFile(key, statePath);
                }
            }
        }
        catch (FileNotFoundException)
        {
            // Start with empty data.
        }

        _isLoaded = true;
    }

    void KeepDamagedFile(string key, string? resolvedStateDirectory = null)
    {
        var stateDirectory = resolvedStateDirectory ?? StateDirectoryResolver.Resolve(_customStateDirectory);
        var path = Path.Combine(stateDirectory, key + ".json");
        var damagedFile = path + ".damaged";

        for (var number = 2; File.Exists(damagedFile); number++)
        {
            damagedFile = $"{path}.damaged{number}";
        }

        try
        {
            File.Move(path, damagedFile);
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception);
            damagedFile = path;
            _keysNotToWrite.Add(key);
        }

        DamagedFiles.Add(damagedFile);
    }
}
