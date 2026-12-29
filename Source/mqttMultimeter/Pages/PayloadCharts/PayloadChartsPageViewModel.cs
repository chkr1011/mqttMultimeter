using System.Reactive.Disposables;
using System.Reactive.Linq;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.PayloadCharts.State;
using mqttMultimeter.Services.Charting;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.State;
using MQTTnet;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed record TimeWindowOption(string Label, TimeSpan? Window)
{
    public int Seconds => Window.HasValue ? (int)Window.Value.TotalSeconds : 0;
}

public sealed class PayloadChartsPageViewModel : BasePageViewModel
{
    public static readonly IReadOnlyList<TimeWindowOption> TimeWindowOptions =
    [
        new("30 sec", TimeSpan.FromSeconds(30)),
        new("1 min", TimeSpan.FromMinutes(1)),
        new("5 min", TimeSpan.FromMinutes(5)),
        new("15 min", TimeSpan.FromMinutes(15)),
        new("1 hour", TimeSpan.FromHours(1)),
        new("All", null)
    ];

    public static readonly IReadOnlyList<int> SampleCapOptions = [500, 2_000, 5_000, 10_000];

    public static readonly IReadOnlyList<ChartInterpolationMode> InterpolationOptions =
    [
        ChartInterpolationMode.Linear,
        ChartInterpolationMode.Stepped,
        ChartInterpolationMode.Smooth
    ];

    readonly IMqttClientService _mqttClientService;
    readonly ILogger<PayloadChartsPageViewModel> _logger;
    readonly Func<string?>? _activeConnectionNameProvider;

    CompositeDisposable _streamCleanup = new();

    public PayloadChartsPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<PayloadChartsPageViewModel> logger,
        IStateService? stateService = null,
        Func<string?>? activeConnectionNameProvider = null)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _activeConnectionNameProvider = activeConnectionNameProvider;

        if (stateService is not null)
        {
            stateService.Saving += SaveState;
            LoadState(stateService);
        }

        IsConnected = _mqttClientService.IsConnected;
        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
    }

    public event Action<InflightPageItemViewModel>? RepeatMessageRequested;

    public bool IsConnected
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            foreach (var chart in Items.Collection)
            {
                chart.NotifyConnectionStateChanged();
            }
        }
    }

    public PageItemsViewModel<PayloadChartItemViewModel> Items { get; } = new();

    public (IReadOnlyList<PlotTargetChartOption> Charts, Guid? SelectedChartId) GetTargetChartOptions()
    {
        var charts = Items.Collection
            .Select(c => new PlotTargetChartOption(c.Id, c.Name))
            .ToList();
        return (charts, Items.SelectedItem?.Id);
    }

    public PayloadChartItemViewModel AddItem() => AddItem(name: null, id: null);

    public PayloadChartItemViewModel AddItem(string? name, Guid? id = null)
    {
        var chartName = string.IsNullOrWhiteSpace(name)
            ? $"Chart {Items.Collection.Count + 1}"
            : name.Trim();

        var connectionName = _activeConnectionNameProvider?.Invoke();
        var item = new PayloadChartItemViewModel(this, chartName)
        {
            Id = id ?? Guid.NewGuid(),
            ConnectionName = string.IsNullOrWhiteSpace(connectionName) ? null : connectionName
        };

        Items.Collection.Add(item);
        Items.SelectedItem = item;
        return item;
    }

    public void RequestRepeatMessage(InflightPageItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        RepeatMessageRequested?.Invoke(item);
    }

    public async void DeleteRetainedMessage(InflightPageItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Topic))
        {
            return;
        }

        try
        {
            var message = new MqttApplicationMessageBuilder()
                .WithTopic(item.Topic)
                .WithQualityOfServiceLevel(item.QualityOfServiceLevel)
                .WithRetainFlag(true)
                .WithPayload(ArraySegment<byte>.Empty)
                .Build();

            await _mqttClientService.Publish(message, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting retained message on topic {Topic}", item.Topic);
            App.ShowException(ex);
        }
    }

    public PayloadChartItemViewModel DuplicateItem(PayloadChartItemViewModel? source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var preset = source.ToPreset();
        preset.Id = Guid.NewGuid();
        preset.Name = $"{source.Name} (Copy)";

        var copy = new PayloadChartItemViewModel(this, preset.Name);
        copy.ApplyFromPreset(preset);

        Items.Collection.Add(copy);
        Items.SelectedItem = copy;
        return copy;
    }

    public PayloadChartSeriesViewModel PlotTopic(PlotPayloadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return PlotTopic(
            request.Topic,
            request.JsonPath,
            request.SeedHistory,
            request.HintKind,
            request.Axis,
            request.ActivatePage,
            request.CustomLabel,
            request.TargetChartId,
            request.NewChartName,
            request.SeedMessages);
    }

    public PayloadChartSeriesViewModel PlotTopic(
        string topic,
        string? jsonPath = null,
        IReadOnlyList<(DateTime Timestamp, byte[] Payload)>? seedHistory = null,
        PlottableFieldKind? hintKind = null,
        ChartYAxis axis = ChartYAxis.Left,
        bool activatePage = true,
        string? customLabel = null,
        Guid? targetChartId = null,
        string? newChartName = null,
        IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? seedMessages = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        PayloadChartItemViewModel targetChart;
        if (targetChartId.HasValue)
        {
            var existing = Items.Collection.FirstOrDefault(c => c.Id == targetChartId.Value);
            if (existing is not null)
            {
                targetChart = existing;
                Items.SelectedItem = existing;
            }
            else
            {
                var name = string.IsNullOrWhiteSpace(newChartName) ? BuildDefaultChartName(topic) : newChartName;
                targetChart = AddItem(name, targetChartId.Value);
            }
        }
        else
        {
            targetChart = Items.SelectedItem ?? AddItem(string.IsNullOrWhiteSpace(newChartName) ? BuildDefaultChartName(topic) : newChartName);
        }

        var series = targetChart.PlotTopic(topic, jsonPath, seedHistory, hintKind, axis, customLabel, seedMessages);

        if (activatePage)
        {
            RequestActivation();
        }

        return series;
    }

    public void IngestBatch(IList<MqttApplicationMessage> batch, DateTimeOffset? timestampOverride = null)
    {
        if (Items.Collection.Count == 0 || batch.Count == 0)
        {
            return;
        }

        var now = timestampOverride ?? DateTimeOffset.UtcNow;
        foreach (var chart in Items.Collection)
        {
            chart.IngestBatch(batch, now);
        }
    }

    internal static string BuildDefaultChartName(string topic)
    {
        var trimmed = topic.Trim('/');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return "Chart 1";
        }

        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash >= 0 && lastSlash < trimmed.Length - 1
            ? trimmed[(lastSlash + 1)..]
            : trimmed;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        IsConnected = true;
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();

        var subscription = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
                args.Stream
                    .Select(e => e.ApplicationMessage)
                    .Buffer(TimeSpan.FromMilliseconds(Math.Max(50, args.BufferMs)))
                    .Where(batch => batch.Count > 0),
                RxSchedulers.MainThreadScheduler)
            .Subscribe(
                batch => IngestBatch(batch),
                ex => _logger.LogError(ex, "Error ingesting MQTT message batch into Payload Charts"));

        _streamCleanup.Add(subscription);
    }

    void OnMessageStreamDisconnected()
    {
        IsConnected = false;
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }

    void LoadState(IStateService stateService)
    {
        if (!stateService.TryGet(PayloadChartsPageState.Key, out PayloadChartsPageState? state) || state is null)
        {
            return;
        }

        var savedCharts = state.Charts.Count > 0 ? state.Charts : state.Presets;
        Items.Collection.Clear();

        foreach (var saved in savedCharts)
        {
            if (string.IsNullOrWhiteSpace(saved.Name))
            {
                continue;
            }

            var chart = new PayloadChartItemViewModel(this, saved.Name)
            {
                Id = saved.Id == Guid.Empty ? Guid.NewGuid() : saved.Id
            };
            chart.ApplyFromPreset(saved);
            Items.Collection.Add(chart);
        }

        Items.SelectedItem = Items.Collection.FirstOrDefault();
    }

    void SaveState(object? sender, SavingStateEventArgs e)
    {
        var state = new PayloadChartsPageState
        {
            Charts = Items.Collection.Select(c => c.ToPreset()).ToList()
        };
        e.StateService.Set(PayloadChartsPageState.Key, state);
    }
}
