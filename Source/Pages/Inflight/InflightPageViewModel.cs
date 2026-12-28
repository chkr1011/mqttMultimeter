using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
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

namespace mqttMultimeter.Pages.Inflight;

public sealed class InflightPageViewModel : StreamRecordingPageViewModelBase<InflightPageItemViewModel>
{
    readonly InflightPageItemExportService _exportService;
    readonly ILogger<InflightPageViewModel> _logger;
    readonly IMqttClientService _mqttClientService;
    readonly Subject<string?> _immediateFilterSubject = new();

    long _counter;

    public InflightPageViewModel(
        IMqttClientService mqttClientService,
        InflightPageItemExportService exportService,
        ILogger<InflightPageViewModel> logger)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _logger = logger;

        var filter = Observable.Merge(
                this.WhenAnyValue(x => x.FilterText).Throttle(TimeSpan.FromMilliseconds(800)),
                _immediateFilterSubject)
            .Select(BuildFilter);

        Items = BindStreamItems(
            source => source
                .Filter(filter)
                .Sort(SortExpressionComparer<InflightPageItemViewModel>.Ascending(t => t.Number)),
            nameof(HasItems),
            nameof(ItemCount));

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += DisconnectBufferedStream;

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

    public bool HasItems => Items.Count > 0;

    public int ItemCount => Items.Count;

    public ReadOnlyObservableCollection<InflightPageItemViewModel> Items { get; }

    public InflightPageItemViewModel? SelectedItem
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void ClearFilter()
    {
        FilterText = string.Empty;
        _immediateFilterSubject.OnNext(string.Empty);
    }

    public void NavigateToTopic(string topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return;
        }

        FilterText = topic;
        _immediateFilterSubject.OnNext(topic);

        SelectedItem = Items.LastOrDefault(i => string.Equals(i.Topic, topic, StringComparison.Ordinal))
            ?? ItemsSource.Items.LastOrDefault(i => string.Equals(i.Topic, topic, StringComparison.Ordinal))
            ?? Items.LastOrDefault();

        RequestActivation();
    }

    public override void ClearItems()
    {
        SelectedItem = null;
        base.ClearItems();
    }

    public void ImportMessages(IList<InflightPageImportedMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var items = new List<InflightPageItemViewModel>(messages.Count);
        foreach (var message in messages)
        {
            items.Add(CreateItemViewModel(message.Message, message.Timestamp));
        }

        ItemsSource.AddRangeAndTrim(items, _mqttClientService.MaxUiItems);
    }

    public Task ExportItems(string path) => _exportService.Export(this, path);

    public Task ImportItems(string path)
    {
        return File.Exists(path) ? _exportService.Import(this, path) : Task.CompletedTask;
    }

    protected override void InsertBatch(IList<InflightPageItemViewModel> batch, int maxUiItems)
    {
        try
        {
            base.InsertBatch(batch, maxUiItems);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error while inserting received MQTT message batch.");
        }
    }

    static Func<InflightPageItemViewModel, bool> BuildFilter(string? searchText)
    {
        if (string.IsNullOrEmpty(searchText))
        {
            return static _ => true;
        }

        return t => t.Topic.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    InflightPageItemViewModel CreateItemViewModel(MqttApplicationMessage applicationMessage, DateTime timestamp)
    {
        var counter = Interlocked.Increment(ref _counter);
        var itemViewModel = InflightPageItemViewModelFactory.Create(applicationMessage, counter, timestamp);

        itemViewModel.RepeatMessageRequested += (_, _) => RepeatMessageRequested?.Invoke(itemViewModel);
        itemViewModel.DeleteRetainedMessageRequested += OnDeleteRetainedMessageRequested;

        return itemViewModel;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        ConnectBufferedStream(
            args,
            e => IsRecordingEnabled &&
                 (!_mqttClientService.IsSysTopicIsolationEnabled ||
                  !e.ApplicationMessage.Topic.StartsWith("$SYS/", StringComparison.Ordinal)),
            e => CreateItemViewModel(e.ApplicationMessage, DateTime.Now),
            ex => _logger.LogError(ex, "Error in message stream."));
    }

    void OnDeleteRetainedMessageRequested(object? sender, EventArgs e)
    {
        var item = (InflightPageItemViewModel)sender!;
        OverlayContent = ProgressIndicatorViewModel.Create($"Deleting retained message...\r\n\r\n{item.Topic}");

        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(item.Topic)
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
}
