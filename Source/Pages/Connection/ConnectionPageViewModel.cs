using Avalonia.Threading;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.State;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public class ConnectionPageViewModel : BasePageViewModel
{
    readonly ConnectionExportService _exportService;
    readonly IMqttClientService _mqttClientService;
    readonly ISecretStore _secretStore;
    readonly HashSet<Guid> _trackedConnectionIds = [];

    public ConnectionPageViewModel(
        IMqttClientService mqttClientService,
        IStateService stateService,
        ConnectionExportService exportService,
        ISecretStore? secretStore = null)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _secretStore = secretStore ?? NullSecretStore.Instance;

        ArgumentNullException.ThrowIfNull(stateService);

        var timer = new DispatcherTimer(TimeSpan.FromSeconds(0.5), DispatcherPriority.Normal, CheckConnection);
        timer.Start();

        stateService.Saving += SaveState;
        LoadState(stateService);

        mqttClientService.Disconnected += (_, e) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                DisconnectedReason.Reason = e.Reason.ToString();
                DisconnectedReason.AdditionalInformation = e.ReasonString;
            });
        };
    }

    public DisconnectedReasonViewModel DisconnectedReason { get; } = new();

    public bool IsConnected
    {
        get;
        set
        {
            if (this.RaiseAndSetIfChanged(ref field, value) != value)
            {
                return;
            }
            this.RaisePropertyChanged(nameof(CanConnect));
            this.RaisePropertyChanged(nameof(CanDisconnect));
        }
    }

    public bool IsConnecting
    {
        get;
        private set
        {
            if (this.RaiseAndSetIfChanged(ref field, value) != value)
            {
                return;
            }
            this.RaisePropertyChanged(nameof(CanConnect));
            this.RaisePropertyChanged(nameof(CanDisconnect));
        }
    }

    public bool CanConnect => !IsConnecting && !IsConnected;

    public bool CanDisconnect => !IsConnecting && IsConnected;

    public bool IsSecretStoreAvailable => _secretStore.IsAvailable;

    public string? SecretStoreUnavailableReason => _secretStore.UnavailableReason;

    public PageItemsViewModel<ConnectionItemViewModel> Items { get; } = new();

    public void AddItem()
    {
        var newItem = new ConnectionItemViewModel(this)
        {
            Name = "Untitled",
            ServerOptions =
            {
                Host = "localhost"
            }
        };

        Items.Collection.Add(newItem);
        Items.SelectedItem = newItem;
    }

    public Task ExportAllAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        return _exportService.ExportAsync(Items.Collection, stream, cancellationToken);
    }

    public Task ExportItemAsync(ConnectionItemViewModel item, Stream stream, CancellationToken cancellationToken = default)
    {
        return _exportService.ExportAsync(item, stream, cancellationToken);
    }

    public async Task ImportAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var state = await _exportService.ImportAsync(stream, cancellationToken);
        var addedItems = ConnectionPageStateLoader.Append(this, state, secretStore: null, generateNewIds: true);

        if (addedItems.Count > 0)
        {
            Items.SelectedItem = addedItems[0];
        }
    }

    public async Task Connect(ConnectionItemViewModel item)
    {
        if (!CanConnect)
        {
            return;
        }

        try
        {
            IsConnecting = true;

            OverlayContent = ProgressIndicatorViewModel.Create($"Connecting with '{item.ServerOptions.Host}'...");

            var response = await _mqttClientService.Connect(item);
            
            item.Response.ApplyResponse(response);

            // Immediately update connection state
            IsConnected = _mqttClientService.IsConnected;

            DisconnectedReason.Clear();
        }
        catch (Exception exception)
        {
            // Ensure proper UI state before showing the exception.
            IsConnecting = false;
            IsConnected = false;

            App.ShowException(exception);
        }
        finally
        {
            IsConnecting = false;
            OverlayContent = null;
        }
    }

    public async Task Disconnect(ConnectionItemViewModel item)
    {
        if (!CanDisconnect)
        {
            return;
        }

        try
        {
            await _mqttClientService.Disconnect();
            // Immediately update connection state
            IsConnected = false;
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }

    void CheckConnection(object? sender, EventArgs e)
    {
        IsConnected = _mqttClientService.IsConnected;
    }

    void LoadState(IStateService stateService)
    {
        stateService.TryGet(ConnectionPageState.Key, out ConnectionPageState? state);
        ConnectionPageStateLoader.Apply(this, state, _secretStore);

        _trackedConnectionIds.Clear();
        foreach (var item in Items.Collection)
        {
            _trackedConnectionIds.Add(item.Id);
        }

        Items.SelectedItem = Items.Collection.FirstOrDefault();
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        PersistSecrets();

        var state = ConnectionPageStateFactory.Create(this);
        eventArgs.StateService.Set(ConnectionPageState.Key, state);
    }

    void PersistSecrets()
    {
        if (!_secretStore.IsAvailable)
        {
            return;
        }

        var currentIds = new HashSet<Guid>();

        foreach (var item in Items.Collection)
        {
            currentIds.Add(item.Id);

            PersistSecret(ConnectionSecretKeys.Password(item.Id), item.SessionOptions.SavePassword, item.SessionOptions.Password);
            PersistSecret(ConnectionSecretKeys.AuthenticationData(item.Id), item.SessionOptions.SaveAuthenticationData, item.SessionOptions.AuthenticationData);
            PersistSecret(ConnectionSecretKeys.CertificatePassword(item.Id), item.SessionOptions.SaveCertificatePassword, item.SessionOptions.CertificatePassword);
        }

        foreach (var removedId in _trackedConnectionIds)
        {
            if (currentIds.Contains(removedId))
            {
                continue;
            }

            _secretStore.DeleteSecret(ConnectionSecretKeys.Password(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.AuthenticationData(removedId));
            _secretStore.DeleteSecret(ConnectionSecretKeys.CertificatePassword(removedId));
        }

        _trackedConnectionIds.Clear();
        foreach (var id in currentIds)
        {
            _trackedConnectionIds.Add(id);
        }
    }

    void PersistSecret(string key, bool shouldSave, string value)
    {
        if (shouldSave && !string.IsNullOrEmpty(value))
        {
            _secretStore.SetSecret(key, value);
        }
        else
        {
            _secretStore.DeleteSecret(key);
        }
    }
}