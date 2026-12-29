using System.Buffers;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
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
    int _nextPaletteIndex;

    public PayloadChartsPageViewModel(
        IMqttClientService mqttClientService,
        ILogger<PayloadChartsPageViewModel> logger,
        IStateService? stateService = null,
        Func<string?>? activeConnectionNameProvider = null)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _activeConnectionNameProvider = activeConnectionNameProvider;

        SelectedTimeWindow = TimeWindowOptions[2]; // 5 min default

        if (stateService is not null)
        {
            stateService.Saving += SaveState;
            LoadState(stateService);
        }

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
    }

    public event Action? ResetZoomRequested;

    public ObservableCollection<PayloadChartSeriesViewModel> Series { get; } = [];

    public ObservableCollection<PayloadChartPreset> Presets { get; } = [];

    public IReadOnlyList<MultiSeriesChartSeriesData> RenderSeries
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public bool HasSeries => Series.Count > 0;

    public bool HasPresets => Presets.Count > 0;

    public bool IsPaused
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            FrozenUntil = value ? DateTimeOffset.UtcNow : null;
            this.RaisePropertyChanged(nameof(PauseButtonLabel));

            if (!value)
            {
                RefreshRenderSnapshot();
            }
        }
    }

    public string PauseButtonLabel => IsPaused ? "Resume" : "Pause";

    public DateTimeOffset? FrozenUntil
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public TimeWindowOption SelectedTimeWindow
    {
        get;
        set
        {
            if (value is null || Equals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(RollingWindow));
        }
    }

    public TimeSpan? RollingWindow => SelectedTimeWindow.Window;

    public int MaxSamplesPerSeries
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 50, 50_000);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            foreach (var s in Series)
            {
                s.ResizeBuffer(clamped);
            }

            RefreshRenderSnapshot();
        }
    } = 2_000;

    public bool UseNormalizedScaling
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ChartInterpolationMode DefaultInterpolation
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            foreach (var s in Series)
            {
                if (!s.IsDiscreteState)
                {
                    s.Interpolation = value;
                }
            }

            RefreshRenderSnapshot();
        }
    } = ChartInterpolationMode.Linear;

    public bool IsChartZoomed
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string NewSeriesTopic
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(CanAddManualSeries));
        }
    } = string.Empty;

    public string NewSeriesJsonPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public string NewSeriesLabel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public bool NewSeriesUseRightAxis
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanAddManualSeries => !string.IsNullOrWhiteSpace(NewSeriesTopic);

    public string NewPresetName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(CanSavePreset));
        }
    } = string.Empty;

    public bool CanSavePreset => !string.IsNullOrWhiteSpace(NewPresetName) && HasSeries;

    public string SeriesCountSummaryText =>
        Series.Count == 1 ? "1 series" : $"{Series.Count} series";

    public void TogglePause() => IsPaused = !IsPaused;

    public void RequestResetZoom() => ResetZoomRequested?.Invoke();

    public void ClearAllData()
    {
        foreach (var s in Series)
        {
            s.Clear();
        }

        RefreshRenderSnapshot();
    }

    public void RemoveAllSeries()
    {
        foreach (var s in Series)
        {
            s.VisualConfigChanged -= OnSeriesVisualConfigChanged;
        }

        Series.Clear();
        NotifySeriesCollectionChanged();
        RefreshRenderSnapshot();
    }

    public PayloadChartSeriesViewModel AddManualSeries()
    {
        if (string.IsNullOrWhiteSpace(NewSeriesTopic))
        {
            throw new InvalidOperationException("Topic is required.");
        }

        var series = AddOrGetSeries(
            NewSeriesTopic,
            NewSeriesJsonPath,
            NewSeriesLabel,
            NewSeriesUseRightAxis ? ChartYAxis.Right : ChartYAxis.Left,
            DefaultInterpolation,
            isDiscreteState: false);

        NewSeriesTopic = string.Empty;
        NewSeriesJsonPath = string.Empty;
        NewSeriesLabel = string.Empty;
        NewSeriesUseRightAxis = false;

        return series;
    }

    public PayloadChartSeriesViewModel PlotTopic(
        string topic,
        string? jsonPath = null,
        IReadOnlyList<(DateTime Timestamp, byte[] Payload)>? seedHistory = null,
        PlottableFieldKind? hintKind = null,
        ChartYAxis axis = ChartYAxis.Left,
        bool activatePage = true,
        string? customLabel = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        var isDiscrete = hintKind is PlottableFieldKind.Boolean or PlottableFieldKind.DiscreteState;
        var interpolation = isDiscrete ? ChartInterpolationMode.Stepped : DefaultInterpolation;

        var series = AddOrGetSeries(topic, jsonPath, customLabel, axis, interpolation, isDiscrete);

        if (seedHistory is { Count: > 0 } && series.SampleCount == 0)
        {
            foreach (var (ts, payload) in seedHistory)
            {
                var dto = ts.Kind == DateTimeKind.Utc
                    ? new DateTimeOffset(ts, TimeSpan.Zero)
                    : new DateTimeOffset(ts.ToUniversalTime(), TimeSpan.Zero);
                series.TryIngest(payload, dto);
            }

            series.RefreshStatsFromBuffer();
            RefreshRenderSnapshot();
        }

        if (activatePage)
        {
            RequestActivation();
        }

        return series;
    }

    public PayloadChartSeriesViewModel AddOrGetSeries(
        string topic,
        string? jsonPath,
        string? label,
        ChartYAxis axis,
        ChartInterpolationMode interpolation,
        bool isDiscreteState,
        string? colorHex = null)
    {
        var trimmedTopic = topic.Trim();
        var trimmedPath = string.IsNullOrWhiteSpace(jsonPath) ? null : jsonPath.Trim();

        var existing = Series.FirstOrDefault(s =>
            string.Equals(s.Topic, trimmedTopic, StringComparison.Ordinal) &&
            string.Equals(s.JsonPath ?? string.Empty, trimmedPath ?? string.Empty, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.IsVisible = true;
            RefreshRenderSnapshot();
            return existing;
        }

        var assignedColor = colorHex ?? NextPaletteColor();
        var vm = new PayloadChartSeriesViewModel(
            trimmedTopic,
            trimmedPath,
            label ?? string.Empty,
            assignedColor,
            axis,
            interpolation,
            MaxSamplesPerSeries,
            isDiscreteState);

        vm.VisualConfigChanged += OnSeriesVisualConfigChanged;
        Series.Add(vm);
        NotifySeriesCollectionChanged();
        RefreshRenderSnapshot();
        return vm;
    }

    public void RemoveSeries(PayloadChartSeriesViewModel? series)
    {
        if (series is null)
        {
            return;
        }

        series.VisualConfigChanged -= OnSeriesVisualConfigChanged;
        if (Series.Remove(series))
        {
            NotifySeriesCollectionChanged();
            RefreshRenderSnapshot();
        }
    }

    public bool SavePreset(string? name = null)
    {
        var presetName = (name ?? NewPresetName).Trim();
        if (string.IsNullOrEmpty(presetName) || Series.Count == 0)
        {
            return false;
        }

        var connectionName = _activeConnectionNameProvider?.Invoke();
        var preset = new PayloadChartPreset
        {
            Name = presetName,
            ConnectionName = string.IsNullOrWhiteSpace(connectionName) ? null : connectionName,
            TimeWindowSeconds = SelectedTimeWindow.Seconds,
            MaxSamplesPerSeries = MaxSamplesPerSeries,
            UseNormalizedScaling = UseNormalizedScaling,
            DefaultInterpolation = DefaultInterpolation,
            Series = Series.Select(s => new PayloadChartSeriesPreset
            {
                Topic = s.Topic,
                JsonPath = s.JsonPath,
                Label = s.Label,
                ColorHex = s.ColorHex,
                Axis = s.Axis,
                Interpolation = s.Interpolation,
                IsVisible = s.IsVisible,
                IsDiscreteState = s.IsDiscreteState
            }).ToList()
        };

        var existingIdx = -1;
        for (var i = 0; i < Presets.Count; i++)
        {
            if (string.Equals(Presets[i].Name, presetName, StringComparison.OrdinalIgnoreCase))
            {
                existingIdx = i;
                break;
            }
        }

        if (existingIdx >= 0)
        {
            Presets[existingIdx] = preset;
        }
        else
        {
            Presets.Add(preset);
        }

        NewPresetName = string.Empty;
        this.RaisePropertyChanged(nameof(HasPresets));
        return true;
    }

    public void LoadPreset(PayloadChartPreset? preset)
    {
        if (preset is null)
        {
            return;
        }

        RemoveAllSeries();

        SelectedTimeWindow = TimeWindowOptions.FirstOrDefault(w => w.Seconds == preset.TimeWindowSeconds)
            ?? TimeWindowOptions[2];
        MaxSamplesPerSeries = preset.MaxSamplesPerSeries > 0 ? preset.MaxSamplesPerSeries : 2_000;
        UseNormalizedScaling = preset.UseNormalizedScaling;
        DefaultInterpolation = preset.DefaultInterpolation;

        foreach (var s in preset.Series)
        {
            var added = AddOrGetSeries(
                s.Topic,
                s.JsonPath,
                s.Label,
                s.Axis,
                s.Interpolation,
                s.IsDiscreteState,
                s.ColorHex);
            added.IsVisible = s.IsVisible;
        }

        RefreshRenderSnapshot();
    }

    public void DeletePreset(PayloadChartPreset? preset)
    {
        if (preset is not null && Presets.Remove(preset))
        {
            this.RaisePropertyChanged(nameof(HasPresets));
        }
    }

    public string ExportCsv()
    {
        var exportSeries = Series
            .Where(s => s.IsVisible)
            .Select(s => s.BuildCsvSeries())
            .ToList();

        return PayloadChartCsvExporter.ExportToString(exportSeries);
    }

    public void IngestBatch(IList<MqttApplicationMessage> batch, DateTimeOffset? timestampOverride = null)
    {
        if (Series.Count == 0 || batch.Count == 0)
        {
            return;
        }

        var now = timestampOverride ?? DateTimeOffset.UtcNow;
        var anyUpdated = false;

        foreach (var message in batch)
        {
            if (string.IsNullOrEmpty(message.Topic))
            {
                continue;
            }

            byte[]? payloadBytes = null;
            foreach (var series in Series)
            {
                if (!string.Equals(series.Topic, message.Topic, StringComparison.Ordinal))
                {
                    continue;
                }

                payloadBytes ??= message.Payload.Length > 0 ? message.Payload.ToArray() : [];
                if (series.TryIngest(payloadBytes, now))
                {
                    anyUpdated = true;
                }
            }
        }

        if (!anyUpdated)
        {
            return;
        }

        foreach (var s in Series)
        {
            s.RefreshStatsFromBuffer();
        }

        if (!IsPaused)
        {
            RefreshRenderSnapshot();
        }
    }

    public void RefreshRenderSnapshot()
    {
        var visible = new List<MultiSeriesChartSeriesData>(Series.Count);
        foreach (var s in Series)
        {
            if (s.IsVisible)
            {
                visible.Add(s.BuildRenderData());
            }
        }

        RenderSeries = visible;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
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
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }

    void OnSeriesVisualConfigChanged() => RefreshRenderSnapshot();

    void NotifySeriesCollectionChanged()
    {
        this.RaisePropertyChanged(nameof(HasSeries));
        this.RaisePropertyChanged(nameof(CanSavePreset));
        this.RaisePropertyChanged(nameof(SeriesCountSummaryText));
    }

    string NextPaletteColor()
    {
        var color = PayloadChartSeriesViewModel.PaletteHexColors[_nextPaletteIndex % PayloadChartSeriesViewModel.PaletteHexColors.Length];
        _nextPaletteIndex++;
        return color;
    }

    void LoadState(IStateService stateService)
    {
        if (!stateService.TryGet(PayloadChartsPageState.Key, out PayloadChartsPageState? state) || state is null)
        {
            return;
        }

        Presets.Clear();
        foreach (var preset in state.Presets)
        {
            if (!string.IsNullOrWhiteSpace(preset.Name))
            {
                Presets.Add(preset);
            }
        }

        this.RaisePropertyChanged(nameof(HasPresets));
    }

    void SaveState(object? sender, SavingStateEventArgs e)
    {
        var state = new PayloadChartsPageState
        {
            Presets = [.. Presets]
        };
        e.StateService.Set(PayloadChartsPageState.Key, state);
    }
}
