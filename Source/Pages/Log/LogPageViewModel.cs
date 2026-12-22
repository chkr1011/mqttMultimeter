using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading.Tasks;
using DynamicData;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Extensions;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Diagnostics.Logger;
using ReactiveUI;

namespace mqttMultimeter.Pages.Log;

public sealed class LogPageViewModel : BasePageViewModel
{
    bool _isRecordingEnabled;
    readonly MqttClientService _mqttClientService;
    readonly ReadOnlyObservableCollection<LogItemViewModel> _applicationItems;
    readonly SourceList<LogItemViewModel> _applicationItemsSource = new();
    readonly ReadOnlyObservableCollection<LogItemViewModel> _clientItems;
    readonly SourceList<LogItemViewModel> _clientItemsSource = new();
    CompositeDisposable _streamCleanup = new();
    EnumViewModel<LogSource> _selectedSource;

    public LogPageViewModel(MqttClientService mqttClientService, ApplicationLog applicationLog)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        ArgumentNullException.ThrowIfNull(applicationLog);

        _selectedSource = Sources[0];

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(_applicationItemsSource.Connect(), RxSchedulers.MainThreadScheduler)
            .Bind(out _applicationItems)
            .Subscribe();

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(_clientItemsSource.Connect(), RxSchedulers.MainThreadScheduler)
            .Bind(out _clientItems)
            .Subscribe();

        RecordApplicationEntries(applicationLog);

        // Subscribe to session events for reactive stream lifecycle
        _mqttClientService.LogStreamConnected += OnLogStreamConnected;
        _mqttClientService.LogStreamDisconnected += OnLogStreamDisconnected;
    }

    /// <summary>
    /// Adds the MQTT client entries to the export. Off at first, as they contain topics and client data.
    /// </summary>
    public bool IsClientLogExported
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsClientLogShown => SelectedSource.Value == LogSource.MqttClient;

    public bool IsRecordingEnabled
    {
        get => _isRecordingEnabled;
        private set => this.RaiseAndSetIfChanged(ref _isRecordingEnabled, value);
    }

    /// <summary>
    /// The entries of the selected list.
    /// </summary>
    public ReadOnlyObservableCollection<LogItemViewModel> Items => IsClientLogShown ? _clientItems : _applicationItems;

    public EnumViewModel<LogSource> SelectedSource
    {
        get => _selectedSource;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSource, value);
            this.RaisePropertyChanged(nameof(IsClientLogShown));
            this.RaisePropertyChanged(nameof(Items));
        }
    }

    public IReadOnlyList<EnumViewModel<LogSource>> Sources { get; } =
    [
        new("Application", LogSource.Application),
        new("MQTT client", LogSource.MqttClient)
    ];

    /// <summary>
    /// Writes the report of the lists. Only the copy of the lists is made on the calling thread.
    /// </summary>
    public Task Export(string path)
    {
        var entries = _applicationItems.Select(item => item.Entry).ToArray();
        var clientEntries = IsClientLogExported ? _clientItems.Select(item => item.Entry).ToArray() : null;

        return Task.Run(() => File.WriteAllTextAsync(path, LogReport.Create(AppVersions.Current, entries, clientEntries)));
    }

    public void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }

    public void ClearItems()
    {
        var itemsSource = IsClientLogShown ? _clientItemsSource : _applicationItemsSource;
        itemsSource.Clear();
    }

    static LogItemViewModel MapLogEvent(MqttNetLogMessagePublishedEventArgs eventArgs)
    {
        var logMessage = eventArgs.LogMessage;

        var level = logMessage.Level switch
        {
            MqttNetLogLevel.Verbose => LogLevel.Trace,
            MqttNetLogLevel.Info => LogLevel.Information,
            MqttNetLogLevel.Warning => LogLevel.Warning,
            _ => LogLevel.Error
        };

        // MQTTnet gives the time in UTC.
        var timestamp = new DateTimeOffset(logMessage.Timestamp).ToLocalTime();
        var entry = new ApplicationLogEntry(timestamp, level, logMessage.Source, logMessage.Message, logMessage.Exception?.ToString());

        return new LogItemViewModel(entry, logMessage.Level.ToString());
    }

    void OnLogStreamConnected(StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();

        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Where(_ => IsRecordingEnabled)
                    .Select(MapLogEvent)                        // transform on stream thread
                    .Buffer(TimeSpan.FromMilliseconds(args.BufferMs))
                    .Where(batch => batch.Count > 0),
                RxSchedulers.MainThreadScheduler)               // only the insert hits the UI thread
            .Subscribe(batch => _clientItemsSource.AddRangeAndTrim(batch, args.MaxUiItems));

        _streamCleanup.Add(subscription);
    }

    void OnLogStreamDisconnected()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }

    /// <summary>
    /// The application log is always shown, without recording. It has its own cap, so a flood in
    /// the client log never removes an error of the app.
    /// </summary>
    void RecordApplicationEntries(ApplicationLog applicationLog)
    {
        var maxItems = Math.Max(applicationLog.Settings.PageEntries, 1);
        var buffer = TimeSpan.FromMilliseconds(Math.Max(applicationLog.Settings.PageBufferMs, 50));

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                applicationLog.Entries
                    .Select(entry => new LogItemViewModel(entry, entry.Level.ToString()))
                    .Buffer(buffer)
                    .Where(batch => batch.Count > 0),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(batch => _applicationItemsSource.AddRangeAndTrim(batch, maxItems));
    }
}
