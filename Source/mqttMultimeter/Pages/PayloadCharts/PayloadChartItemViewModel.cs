using System.Buffers;
using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.PayloadCharts.State;
using mqttMultimeter.Services.Charting;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed class PayloadChartItemViewModel : BaseViewModel
{
    int _nextPaletteIndex;

    public PayloadChartItemViewModel(PayloadChartsPageViewModel ownerPage, string name = "Untitled Chart")
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Name = string.IsNullOrWhiteSpace(name) ? "Untitled Chart" : name.Trim();
        SelectedTimeWindow = PayloadChartsPageViewModel.TimeWindowOptions[2]; // 5 min default
    }

    public event Action? ResetZoomRequested;

    public Guid Id { get; init; } = Guid.NewGuid();

    public PayloadChartsPageViewModel OwnerPage { get; }

    public ObservableCollection<PayloadChartSeriesViewModel> Series { get; } = [];

    public IReadOnlyList<MultiSeriesChartSeriesData> RenderSeries
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = "Untitled Chart";

    public string? ConnectionName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(Subtitle));
        }
    }

    public string Subtitle
    {
        get
        {
            var countPart = Series.Count switch
            {
                0 => "Empty chart",
                1 => "1 series",
                _ => $"{Series.Count} series"
            };

            var statusPart = IsPaused ? "Paused" : "Live";
            return Series.Count == 0
                ? (string.IsNullOrWhiteSpace(ConnectionName) ? countPart : $"{countPart} · {ConnectionName}")
                : (string.IsNullOrWhiteSpace(ConnectionName) ? $"{countPart} · {statusPart}" : $"{countPart} · {statusPart} · {ConnectionName}");
        }
    }

    public bool HasSeries => Series.Count > 0;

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
            this.RaisePropertyChanged(nameof(Subtitle));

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

    public string SeriesCountSummaryText =>
        Series.Count == 1 ? "1 series" : $"{Series.Count} series";

    public void TogglePause() => IsPaused = !IsPaused;

    public void RequestResetZoom() => ResetZoomRequested?.Invoke();

    public void DuplicateChart() => OwnerPage.DuplicateItem(this);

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

    public string ExportCsv()
    {
        var exportSeries = Series
            .Where(s => s.IsVisible)
            .Select(s => s.BuildCsvSeries())
            .ToList();

        return PayloadChartCsvExporter.ExportToString(exportSeries);
    }

    public void IngestBatch(IList<MqttApplicationMessage> batch, DateTimeOffset now)
    {
        if (Series.Count == 0 || batch.Count == 0)
        {
            return;
        }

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

    public PayloadChartPreset ToPreset() => new()
    {
        Id = Id,
        Name = Name,
        ConnectionName = ConnectionName,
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

    public void ApplyFromPreset(PayloadChartPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        RemoveAllSeries();

        Name = string.IsNullOrWhiteSpace(preset.Name) ? "Untitled Chart" : preset.Name.Trim();
        ConnectionName = preset.ConnectionName;
        SelectedTimeWindow = PayloadChartsPageViewModel.TimeWindowOptions.FirstOrDefault(w => w.Seconds == preset.TimeWindowSeconds)
            ?? PayloadChartsPageViewModel.TimeWindowOptions[2];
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

    void OnSeriesVisualConfigChanged() => RefreshRenderSnapshot();

    void NotifySeriesCollectionChanged()
    {
        this.RaisePropertyChanged(nameof(HasSeries));
        this.RaisePropertyChanged(nameof(SeriesCountSummaryText));
        this.RaisePropertyChanged(nameof(Subtitle));
    }

    string NextPaletteColor()
    {
        var color = PayloadChartSeriesViewModel.PaletteHexColors[_nextPaletteIndex % PayloadChartSeriesViewModel.PaletteHexColors.Length];
        _nextPaletteIndex++;
        return color;
    }
}
