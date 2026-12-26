using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using DynamicData;
using mqttMultimeter.Common;
using mqttMultimeter.Extensions;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Diagnostics.Logger;
using ReactiveUI;

namespace mqttMultimeter.Pages.Log;

public sealed class LogPageViewModel : BasePageViewModel
{
    readonly IMqttClientService _mqttClientService;
    readonly ReadOnlyObservableCollection<LogItemViewModel> _items;
    readonly SourceList<LogItemViewModel> _itemsSource = new();
    CompositeDisposable _streamCleanup = new();

    public LogPageViewModel(IMqttClientService mqttClientService)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(_itemsSource.Connect(), RxSchedulers.MainThreadScheduler)
            .Bind(out _items)
            .Subscribe();

        ((INotifyCollectionChanged)_items).CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasItems));
            this.RaisePropertyChanged(nameof(ItemCount));
        };

        // Subscribe to session events for reactive stream lifecycle
        _mqttClientService.LogStreamConnected += OnLogStreamConnected;
        _mqttClientService.LogStreamDisconnected += OnLogStreamDisconnected;
    }

    public bool IsRecordingEnabled
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasItems => _items.Count > 0;

    public int ItemCount => _items.Count;

    public ReadOnlyObservableCollection<LogItemViewModel> Items => _items;
    
    public void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }
    
    public void ClearItems()
    {
        _itemsSource.Clear();
    }

    static LogItemViewModel MapLogEvent(MqttNetLogMessagePublishedEventArgs eventArgs) => new()
    {
        IsVerbose = eventArgs.LogMessage.Level == MqttNetLogLevel.Verbose,
        IsInformation = eventArgs.LogMessage.Level == MqttNetLogLevel.Info,
        IsWarning = eventArgs.LogMessage.Level == MqttNetLogLevel.Warning,
        IsError = eventArgs.LogMessage.Level == MqttNetLogLevel.Error,
        Timestamp = eventArgs.LogMessage.Timestamp.ToString("HH:mm:ss.fff"),
        Source = eventArgs.LogMessage.Source,
        Message = eventArgs.LogMessage.Message,
        Level = eventArgs.LogMessage.Level.ToString(),
        Exception = eventArgs.LogMessage.Exception?.ToString()
    };

    void InsertLogBatch(IList<LogItemViewModel> batch, int maxUiItems)
    {
        _itemsSource.AddRangeAndTrim(batch, maxUiItems);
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
            .Subscribe(batch => InsertLogBatch(batch, args.MaxUiItems));

        _streamCleanup.Add(subscription);
    }

    void OnLogStreamDisconnected()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }
}