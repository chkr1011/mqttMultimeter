using System.ComponentModel;
using Avalonia.Threading;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Connection.Export;
using mqttMultimeter.Pages.Connection.State;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Mqtt.Tls;
using mqttMultimeter.Services.Secrets;
using mqttMultimeter.Services.State;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public class ConnectionPageViewModel : BasePageViewModel
{
    readonly ConnectionExportService _exportService;
    readonly IMqttClientService _mqttClientService;
    readonly IOAuth2TokenService _oauth2TokenService;
    readonly ITlsBrokerInspectorService _tlsInspectorService;
    readonly ConnectionSecretPersistence _secretPersistence;

    public ConnectionPageViewModel(
        IMqttClientService mqttClientService,
        IStateService stateService,
        ConnectionExportService exportService,
        ISecretStore? secretStore = null,
        IOAuth2TokenService? oauth2TokenService = null,
        ITlsBrokerInspectorService? tlsInspectorService = null)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _secretPersistence = new ConnectionSecretPersistence(secretStore ?? NullSecretStore.Instance);
        _oauth2TokenService = oauth2TokenService ?? new OAuth2TokenService();
        _tlsInspectorService = tlsInspectorService ?? new TlsBrokerInspectorService();

        ArgumentNullException.ThrowIfNull(stateService);

        var timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, OnStatusTimerTick);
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

            if (!value)
            {
                ActiveConnection = null;
            }

            this.RaisePropertyChanged(nameof(CanConnect));
            this.RaisePropertyChanged(nameof(CanDisconnect));
            this.RaisePropertyChanged(nameof(ActiveConnectionName));
        }
    }

    public ConnectionItemViewModel? ActiveConnection
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            if (field is not null)
            {
                field.PropertyChanged -= OnActiveConnectionPropertyChanged;
            }

            this.RaiseAndSetIfChanged(ref field, value);

            if (field is not null)
            {
                field.PropertyChanged += OnActiveConnectionPropertyChanged;
            }

            this.RaisePropertyChanged(nameof(ActiveConnectionName));
        }
    }

    public string? ActiveConnectionName
    {
        get
        {
            if (!IsConnected || ActiveConnection is null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(ActiveConnection.Name))
            {
                return ActiveConnection.Name.Trim();
            }

            return !string.IsNullOrWhiteSpace(ActiveConnection.ServerOptions.Host)
                ? ActiveConnection.ServerOptions.Host.Trim()
                : null;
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

    public bool IsSecretStoreAvailable => _secretPersistence.IsAvailable;

    public string? SecretStoreUnavailableReason => _secretPersistence.UnavailableReason;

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

            ActiveConnection = _mqttClientService.IsConnected ? item : null;
            IsConnected = _mqttClientService.IsConnected;
            DisconnectedReason.Clear();
        }
        catch (Exception exception)
        {
            IsConnecting = false;
            ActiveConnection = null;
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
            IsConnected = false;
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }

    public async Task ReAuthenticate(ConnectionItemViewModel item)
    {
        if (!CanDisconnect)
        {
            return;
        }

        try
        {
            OverlayContent = ProgressIndicatorViewModel.Create("Re-authenticating MQTT 5.0 session...");
            await _mqttClientService.ReAuthenticateAsync(item);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
        finally
        {
            OverlayContent = null;
        }
    }

    public async Task AcquireOAuth2Token(ConnectionItemViewModel item, bool forceRefresh = true)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!item.AuthenticationOptions.OAuth2.IsEnabled)
        {
            return;
        }

        try
        {
            item.AuthenticationOptions.OAuth2.LastError = null;
            OverlayContent = ProgressIndicatorViewModel.Create("Acquiring OAuth2 / JWT token...");

            var resolvedPassword = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.Password);
            var request = item.AuthenticationOptions.OAuth2.ToRequest(
                item.AuthenticationOptions.UserName,
                resolvedPassword,
                static v => EnvironmentVariableResolver.Resolve(v));

            var snapshot = await _oauth2TokenService.GetOrAcquireTokenAsync(item.Id, request, forceRefresh);
            item.AuthenticationOptions.OAuth2.ActiveToken = snapshot;
            item.Response.ApplyJwtInspection(snapshot.JwtInspection);
        }
        catch (Exception exception)
        {
            item.AuthenticationOptions.OAuth2.LastError = exception.Message;
            App.ShowException(exception);
        }
        finally
        {
            OverlayContent = null;
        }
    }

    public async Task InspectTls(ConnectionItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        try
        {
            item.TlsInspection.IsInspecting = true;
            OverlayContent = ProgressIndicatorViewModel.Create($"Inspecting TLS certificate for '{item.ServerOptions.Host}'...");

            var server = item.ServerOptions;
            var request = new TlsInspectionRequest(
                Host: server.Host,
                Port: server.Port,
                TlsVersion: server.SelectedTlsVersion.Value,
                SniTargetHost: server.SniTargetHost,
                AlpnProtocols: server.ParseAlpnProtocols(),
                IgnoreCertificateErrors: server.IgnoreCertificateErrors,
                PinnedSha256Fingerprint: server.PinnedCertificateSha256,
                ClientCertificates: item.AuthenticationOptions.BuildClientCertificateConfigs(static v => EnvironmentVariableResolver.Resolve(v)),
                CaCertificates: item.AuthenticationOptions.BuildCaCertificateConfigs(),
                Timeout: TimeSpan.FromSeconds(Math.Max(1, server.CommunicationTimeout)));

            var report = await _tlsInspectorService.InspectAsync(request);
            item.TlsInspection.ApplyReport(report);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
        finally
        {
            item.TlsInspection.IsInspecting = false;
            OverlayContent = null;
        }
    }

    void OnActiveConnectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConnectionItemViewModel.Name) or null)
        {
            this.RaisePropertyChanged(nameof(ActiveConnectionName));
        }
    }

    void OnStatusTimerTick(object? sender, EventArgs e)
    {
        IsConnected = _mqttClientService.IsConnected;

        if (Items.SelectedItem is { } selected)
        {
            if (selected.AuthenticationOptions.OAuth2.HasActiveToken)
            {
                selected.AuthenticationOptions.OAuth2.RefreshCountdown();
            }

            if (selected.Response.HasJwtInspection)
            {
                selected.Response.RefreshJwtCountdown();
            }
        }
    }

    void LoadState(IStateService stateService)
    {
        stateService.TryGet(ConnectionPageState.Key, out ConnectionPageState? state);
        ConnectionPageStateLoader.Apply(this, state, _secretPersistence.SecretStore);
        _secretPersistence.TrackConnections(Items.Collection);
        Items.SelectedItem = Items.Collection.FirstOrDefault();
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        _secretPersistence.Persist(Items.Collection);

        var state = ConnectionPageStateFactory.Create(this);
        eventArgs.StateService.Set(ConnectionPageState.Key, state);
    }
}
