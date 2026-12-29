using System.Globalization;
using Avalonia.Media;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Services.Charting;
using ReactiveUI;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed class PayloadChartSeriesViewModel : BaseViewModel
{
    public static readonly string[] PaletteHexColors =
    [
        "#2563EB", // Blue
        "#16A34A", // Green
        "#D97706", // Amber
        "#7C3AED", // Violet
        "#0891B2", // Cyan
        "#E11D48", // Rose
        "#EA580C", // Orange
        "#0D9488"  // Teal
    ];

    readonly DiscreteStateMapper _stateMapper = new();
    TimeSeriesRingBuffer _ringBuffer;
    int _colorIndex;

    public PayloadChartSeriesViewModel(
        string topic,
        string? jsonPath,
        string label,
        string colorHex,
        ChartYAxis axis,
        ChartInterpolationMode interpolation,
        int maxSamples,
        bool isDiscreteState = false)
    {
        Id = Guid.NewGuid().ToString("N");
        Topic = topic?.Trim() ?? string.Empty;
        JsonPath = string.IsNullOrWhiteSpace(jsonPath) ? null : jsonPath.Trim();
        Label = string.IsNullOrWhiteSpace(label) ? BuildDefaultLabel(Topic, JsonPath) : label.Trim();
        Axis = axis;
        Interpolation = interpolation;
        IsDiscreteState = isDiscreteState;
        _ringBuffer = new TimeSeriesRingBuffer(Math.Max(50, maxSamples));

        ColorHex = NormalizeColorHex(colorHex);
        _colorIndex = Math.Max(0, Array.FindIndex(PaletteHexColors, c => string.Equals(c, ColorHex, StringComparison.OrdinalIgnoreCase)));
    }

    public event Action? VisualConfigChanged;

    public string Id { get; }

    public string Topic { get; }

    public string? JsonPath { get; }

    public string SourceSubtitle => string.IsNullOrEmpty(JsonPath)
        ? Topic
        : (JsonPath.StartsWith('$') ? $"{Topic}  ·  {JsonPath}" : $"{Topic}  ·  $.{JsonPath}");

    public string Label
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ColorHex
    {
        get;
        set
        {
            var normalized = NormalizeColorHex(value);
            if (string.Equals(field, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, normalized);
            Color = Color.Parse(normalized);
            ColorBrush = new SolidColorBrush(Color);
            this.RaisePropertyChanged(nameof(Color));
            this.RaisePropertyChanged(nameof(ColorBrush));
            VisualConfigChanged?.Invoke();
        }
    } = PaletteHexColors[0];

    public Color Color { get; private set; } = Color.Parse(PaletteHexColors[0]);

    public IBrush ColorBrush { get; private set; } = new SolidColorBrush(Color.Parse(PaletteHexColors[0]));

    public bool IsVisible
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            VisualConfigChanged?.Invoke();
        }
    } = true;

    public ChartYAxis Axis
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(AxisBadgeText));
            this.RaisePropertyChanged(nameof(IsRightAxis));
            VisualConfigChanged?.Invoke();
        }
    }

    public bool IsRightAxis => Axis == ChartYAxis.Right;

    public string AxisBadgeText => Axis == ChartYAxis.Right ? "Y2 (R)" : "Y1 (L)";

    public ChartInterpolationMode Interpolation
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(InterpolationShortLabel));
            VisualConfigChanged?.Invoke();
        }
    }

    public string InterpolationShortLabel => Interpolation switch
    {
        ChartInterpolationMode.Stepped => "Step",
        ChartInterpolationMode.Smooth => "Smooth",
        _ => "Linear"
    };

    public bool IsDiscreteState
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SampleCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string LatestDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string StatsSummaryText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "No samples yet";

    public bool TryIngest(ReadOnlySpan<byte> payload, DateTimeOffset timestamp)
    {
        if (!PayloadValueExtractor.TryExtractValue(
                payload,
                JsonPath,
                _stateMapper,
                out var value,
                out var kind,
                out _))
        {
            return false;
        }

        if (kind is PlottableFieldKind.Boolean or PlottableFieldKind.DiscreteState && !IsDiscreteState)
        {
            IsDiscreteState = true;
            if (Interpolation == ChartInterpolationMode.Linear)
            {
                Interpolation = ChartInterpolationMode.Stepped;
            }
        }

        _ringBuffer.Add(value, timestamp);
        return true;
    }

    public void RefreshStatsFromBuffer()
    {
        var snap = _ringBuffer.GetSnapshot();
        SampleCount = snap.Points.Count;

        if (snap.Points.Count == 0)
        {
            LatestDisplay = "—";
            StatsSummaryText = "No samples yet";
            return;
        }

        if (IsDiscreteState)
        {
            LatestDisplay = _stateMapper.FormatLevel(snap.Latest);
            StatsSummaryText = $"{snap.Points.Count:N0} samples · state";
        }
        else
        {
            LatestDisplay = FormatNumeric(snap.Latest);
            StatsSummaryText = $"Min {FormatNumeric(snap.Min)} · Avg {FormatNumeric(snap.Average)} · Max {FormatNumeric(snap.Max)} · {snap.Points.Count:N0}";
        }
    }

    public MultiSeriesChartSeriesData BuildRenderData()
    {
        var points = _ringBuffer.GetPoints();
        Func<double, string>? formatter = IsDiscreteState ? _stateMapper.FormatLevel : null;

        return new MultiSeriesChartSeriesData(
            Id,
            Label,
            Color,
            Axis,
            Interpolation,
            points,
            IsDiscreteState,
            formatter);
    }

    public CsvExportSeries BuildCsvSeries() =>
        new(Label, _ringBuffer.GetPoints(), IsDiscreteState ? _stateMapper.FormatLevel : null);

    public void ResizeBuffer(int newCapacity)
    {
        var clamped = Math.Max(50, newCapacity);
        if (_ringBuffer.Capacity == clamped)
        {
            return;
        }

        var existing = _ringBuffer.GetPoints();
        var next = new TimeSeriesRingBuffer(clamped);
        var start = Math.Max(0, existing.Count - clamped);
        for (var i = start; i < existing.Count; i++)
        {
            next.Add(existing[i].Value, existing[i].Timestamp);
        }

        _ringBuffer = next;
        RefreshStatsFromBuffer();
    }

    public void Clear()
    {
        _ringBuffer.Clear();
        _stateMapper.Clear();
        RefreshStatsFromBuffer();
    }

    public void ToggleAxis()
    {
        Axis = Axis == ChartYAxis.Left ? ChartYAxis.Right : ChartYAxis.Left;
    }

    public void CycleInterpolation()
    {
        Interpolation = Interpolation switch
        {
            ChartInterpolationMode.Linear => ChartInterpolationMode.Stepped,
            ChartInterpolationMode.Stepped => ChartInterpolationMode.Smooth,
            _ => ChartInterpolationMode.Linear
        };
    }

    public void CycleColor()
    {
        _colorIndex = (_colorIndex + 1) % PaletteHexColors.Length;
        ColorHex = PaletteHexColors[_colorIndex];
    }

    public static string BuildDefaultLabel(string topic, string? jsonPath)
    {
        var shortTopic = topic.Contains('/')
            ? topic[(topic.LastIndexOf('/') + 1)..]
            : topic;

        if (string.IsNullOrWhiteSpace(shortTopic))
        {
            shortTopic = topic;
        }

        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return shortTopic;
        }

        var cleanPath = jsonPath.StartsWith("$.", StringComparison.Ordinal)
            ? jsonPath[2..]
            : (jsonPath.StartsWith('$') ? jsonPath[1..] : jsonPath);

        return $"{shortTopic}.{cleanPath}";
    }

    static string NormalizeColorHex(string? hex)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex.Trim(), out _))
        {
            return hex.Trim();
        }

        return PaletteHexColors[0];
    }

    static string FormatNumeric(double value) =>
        Math.Abs(value - Math.Round(value)) < 0.0005
            ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.###", CultureInfo.InvariantCulture);
}
