using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Threading;
using DynamicData;
using DynamicData.Binding;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using mqttMultimeter.Extensions;
using mqttMultimeter.Pages.Inflight.Export;
using mqttMultimeter.Pages.Inflight.Export.Model;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using ReactiveUI;
using ReactiveUI.Binding;

namespace mqttMultimeter.Pages.Inflight;

public sealed class InflightPageViewModel : BasePageViewModel
{
    readonly InflightPageItemExportService _exportService;
    readonly ILogger<InflightPageViewModel> _logger;
    readonly ReadOnlyObservableCollection<InflightPageItemViewModel> _items;
    readonly SourceList<InflightPageItemViewModel> _itemsSource = new();
    readonly IMqttClientService _mqttClientService;

    CompositeDisposable _streamCleanup = new();
    long _counter;

    public InflightPageViewModel(
        IMqttClientService mqttClientService, 
        InflightPageItemExportService exportService,
        ILogger<InflightPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _logger = logger;

        var filter = this
            .WhenAnyValue(x => x.FilterText)
            .Throttle(TimeSpan.FromMilliseconds(800))
            .Select(BuildFilter);

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                _itemsSource.Connect()
                    .Filter(filter)
                    .Sort(SortExpressionComparer<InflightPageItemViewModel>.Ascending(t => t.Number)),
                RxSchedulers.MainThreadScheduler)
            .Bind(out _items)
            .Subscribe();

        ((INotifyCollectionChanged)_items).CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasItems));
            this.RaisePropertyChanged(nameof(ItemCount));
        };

        // Subscribe to session events for reactive stream lifecycle
        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;

        // Start recording by default
        IsRecordingEnabled = true;
    }

    public event Action<InflightPageItemViewModel>? RepeatMessageRequested;

    public string? FilterText
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasFilterText));
        }
    }

    public bool HasFilterText => !string.IsNullOrEmpty(FilterText);

    public bool HasItems => _items.Count > 0;

    public int ItemCount => _items.Count;

    public void ClearFilter()
    {
        FilterText = string.Empty;
    }

    public bool IsRecordingEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReadOnlyObservableCollection<InflightPageItemViewModel> Items => _items;

    public InflightPageItemViewModel? SelectedItem
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void ImportMessages(IList<InflightPageImportedMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var items = new List<InflightPageItemViewModel>(messages.Count);
        foreach (var message in messages)
        {
            items.Add(CreateItemViewModel(message.Message, message.Timestamp));
        }

        _itemsSource.AddRangeAndTrim(items, _mqttClientService.MaxUiItems);
    }

    public void ClearItems()
    {
        SelectedItem = null;
        _itemsSource.Clear();
    }

    public Task ExportItems(string path)
    {
        return _exportService.Export(this, path);
    }

    public Task ImportItems(string path)
    {
        if (!File.Exists(path))
        {
            return Task.CompletedTask;
        }

        return _exportService.Import(this, path);
    }

    Func<InflightPageItemViewModel, bool> BuildFilter(string? searchText)
    {
        if (string.IsNullOrEmpty(searchText))
        {
            return t => true;
        }

        return t => t.Topic.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    InflightPageItemViewModel CreateItemViewModel(MqttApplicationMessage applicationMessage, DateTime timestamp)
    {
        var counter = Interlocked.Increment(ref _counter);

        var itemViewModel = InflightPageItemViewModelFactory.Create(applicationMessage, counter, timestamp);
        // TODO: Consider using weak event handlers or another approach to avoid potential memory leaks when subscribing to events on the item view models.
        // Be careful with event handlers on the item view models.
        // They can easily capture the whole list item and prevent it from being garbage collected, which can lead to memory leaks if not handled properly.
        // Always ensure that event handlers are unsubscribed when the item is removed from the list or when the page is disposed.
        itemViewModel.RepeatMessageRequested += (_, _) =>
        {
            RepeatApplicationMessage(itemViewModel);
        };

        itemViewModel.DeleteRetainedMessageRequested += OnDeleteRetainedMessageRequested;

        return itemViewModel;
    }

    void InsertItemBatch(IList<InflightPageItemViewModel> batch, int maxUiItems)
    {
        try
        {
            _itemsSource.AddRangeAndTrim(batch, maxUiItems);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error while inserting received MQTT message batch.");
        }
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();

        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Where(e => IsRecordingEnabled
                                && (!_mqttClientService.IsSysTopicIsolationEnabled
                                    || !e.ApplicationMessage.Topic.StartsWith("$SYS/", StringComparison.Ordinal)))
                    .Select(e => CreateItemViewModel(e.ApplicationMessage, DateTime.Now))  // transform on stream thread
                    .Buffer(TimeSpan.FromMilliseconds(args.BufferMs))
                    .Where(batch => batch.Count > 0),
                RxSchedulers.MainThreadScheduler)                          // only the insert hits the UI thread
            .Subscribe(
                batch => InsertItemBatch(batch, args.MaxUiItems),
                ex => _logger.LogError(ex, "Error in message stream."));

        _streamCleanup.Add(subscription);
    }

    void OnMessageStreamDisconnected()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }

    void OnDeleteRetainedMessageRequested(object? sender, EventArgs e)
    {
        var item = (InflightPageItemViewModel)sender!;
        OverlayContent = ProgressIndicatorViewModel.Create($"Deleting retained message...\r\n\r\n{item.Topic}");

        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                // To delete a retained message it is important to set the body to an empty
                // one and setting the retain flag to _true_ as well!
                var message = new MqttApplicationMessageBuilder().WithTopic(item.Topic)
                    .WithQualityOfServiceLevel(item.QualityOfServiceLevel)
                    .WithPayload(ArraySegment<byte>.Empty)
                    .WithRetainFlag()
                    .Build();

                await _mqttClientService.Publish(message, CancellationToken.None);
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
            finally
            {
                OverlayContent = null;
            }
        });
    }

    void RepeatApplicationMessage(InflightPageItemViewModel item)
    {
        RepeatMessageRequested?.Invoke(item);
    }
    
    public void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }
}