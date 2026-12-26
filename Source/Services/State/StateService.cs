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

    /// <summary>
    /// The files that could not be read. They are kept: either renamed, or not written again when that failed.
    /// </summary>
    public List<string> DamagedFiles { get; } = [];

    /// <summary>
    /// True when a damaged file could not be renamed. Its data is not saved then.
    /// </summary>
    public bool HasDataNotToSave => _keysNotToWrite.Count > 0;

    /// <summary>
    /// The path of a folder next to the state files. The folder may not exist yet.
    /// </summary>
    public static string GetFolder(string name)
    {
        var path = OperatingSystem.IsWindows()
            ? GeneratePathForWindows()
            : GeneratePathForLinux();

        Migrate(path);

        return Path.Combine(path, name);
    }

    /// <summary>
    /// Sets and writes one key, for data which must not wait until the app closes.
    /// The file is written on a worker thread.
    /// </summary>
    public Task Save<TData>(string key, TData? data)
    {
        Set(key, data);

        var value = _state[key];
        return Task.Run(() => WriteFile(key, value));
    }

    public void Set<TData>(string key, TData? data)
    {
        _state[key] = _jsonSerializerService.SerializeToNode(data);
    }

    /// <summary>
    /// The data of the key, or null if there is none. Throws if the stored data cannot be read as <typeparamref name="TData"/>,
    /// the file is kept as a damaged one then.
    /// </summary>
    public TData? Get<TData>(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!_isLoaded)
        {
            Load();
        }

        if (!_state.TryGetValue(key, out var value))
        {
            return default;
        }

        try
        {
            return _jsonSerializerService.Deserialize<TData>(value?.ToString() ?? string.Empty);
        }
        catch
        {
            KeepDamagedFile(key);
            // Otherwise the next write puts the unusable data back.
            _state.Remove(key);
            throw;
        }
    }

    public bool TryGet<TData>(string key, out TData? data)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!_isLoaded)
        {
            Load();
        }

        data = default;

        if (!_state.ContainsKey(key))
        {
            return false;
        }

        try
        {
            data = Get<TData>(key);
            return true;
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
        }

        return false;
    }

    public async Task Write()
    {
        Saving?.Invoke(this, new SavingStateEventArgs(this));

        // The state is written into multiple files so that editing and debugging gets
        // easier. So the files can be opened with VSCode etc. for analysis.
        foreach (var state in _state)
        {
            await WriteFile(state.Key, state.Value).ConfigureAwait(false);
        }
    }

    string GeneratePath()
    {
        var path = string.IsNullOrEmpty(_customStateDirectory) ? GetFolder("State") : _customStateDirectory;
        Directory.CreateDirectory(path);

        return path;
    }

    static string GeneratePathForLinux()
    {
        // We follow the XDG Base Directory Specification https://specifications.freedesktop.org/basedir-spec/basedir-spec-latest.html
        var path = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(path))
        {
            // From spec: If $XDG_CONFIG_HOME is either not set or empty, a default equal to $HOME/.config should be used.
            path = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(path))
            {
                path = "~";
            }

            path = Path.Combine(path, ".config");
        }

        return Path.Combine(path, "mqtt-multimeter");
    }

    static string GeneratePathForWindows()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "mqtt-multimeter");
    }

    void Load()
    {
        try
        {
            var statePath = GeneratePath();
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
                    KeepDamagedFile(key);
                }
            }
        }
        catch (FileNotFoundException)
        {
            // In this case we start with empty data.
        }

        _isLoaded = true;
    }

    Task WriteFile(string key, JsonNode? value)
    {
        if (_keysNotToWrite.Contains(key))
        {
            return Task.CompletedTask;
        }

        var path = Path.Combine(GeneratePath(), key + ".json");
        Debug.WriteLine($"Writing state to '{path}'");

        var json = _jsonSerializerService.SerializeToString(value);
        return File.WriteAllTextAsync(path, json);
    }

    void KeepDamagedFile(string key)
    {
        var path = Path.Combine(GeneratePath(), key + ".json");
        var damagedFile = path + ".damaged";

        // Do not replace a file that was kept earlier.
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
            // Nothing to keep. The file was deleted, or the data was set and not written yet.
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The app can start without the file. Leave it where it is and do not replace it.
            Debug.WriteLine(exception);
            damagedFile = path;
            _keysNotToWrite.Add(key);
        }

        DamagedFiles.Add(damagedFile);
    }

    static void Migrate(string destinationPath)
    {
        try
        {
            // The first version of the app was named "MQTTnetApp". That is the reason for the different name.
            var legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".MQTTnetApp");

            if (!Directory.Exists(legacyPath))
            {
                // There is nothing to migrate...
                return;
            }

            if (Directory.Exists(destinationPath))
            {
                // If the new directory exist we create a backup of the data so that the user can manually restore the data.
                Directory.Move(destinationPath, destinationPath + "-backup-" + Guid.NewGuid());
            }

            Directory.Move(legacyPath, destinationPath);
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
        }
    }
}