using System.Globalization;
using Avalonia.Media;
using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Services.Charting;
using ReactiveUI;

namespace mqttMultimeter.Pages.PayloadCharts;

public sealed record ChartColorSwatch(string Name, string Hex)
{
    public IBrush Brush { get; } = new SolidColorBrush(Color.Parse(Hex)).ToImmutable();
}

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

    public static readonly IReadOnlyList<ChartColorSwatch> ColorSwatches =
    [
        new("Blue", "#2563EB"),
        new("Green", "#16A34A"),
        new("Amber", "#D97706"),
        new("Violet", "#7C3AED"),
        new("Cyan", "#0891B2"),
        new("Rose", "#E11D48"),
        new("Orange", "#EA580C"),
        new("Teal", "#0D9488"),
        new("Indigo", "#4F46E5"),
        new("Emerald", "#10B981"),
        new("Yellow", "#EAB308"),
        new("Fuchsia", "#C026D3"),
        new("Sky", "#0284C7"),
        new("Red", "#DC2626"),
        new("Lime", "#65A30D"),
        new("Slate", "#64748B")
    ];

    readonly DiscreteStateMapper _stateMapper = new();
    TimeSeriesRingBuffer _ringBuffer;
    int _colorIndex;
    bool _isSyncingColorComponents;
    byte[]? _editSamplePayload;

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
        SyncColorComponentsFromColor(Color);
        _colorIndex = Math.Max(0, Array.FindIndex(PaletteHexColors, c => string.Equals(c, ColorHex, StringComparison.OrdinalIgnoreCase)));
    }

    public event Action? VisualConfigChanged;

    public string Id { get; }

    public string Topic { get; }

    public string? JsonPath
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SourceSubtitle));
        }
    }

    public string SourceSubtitle => string.IsNullOrEmpty(JsonPath)
        ? Topic
        : (JsonPath.StartsWith('$') ? $"{Topic}  ·  {JsonPath}" : $"{Topic}  ·  $.{JsonPath}");

    public string Label
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            VisualConfigChanged?.Invoke();
        }
    }

    public int UnmatchedMessageCount
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnmatchedMessages));
            this.RaisePropertyChanged(nameof(UnmatchedBadgeText));
            this.RaisePropertyChanged(nameof(UnmatchedTooltip));
        }
    }

    public bool HasUnmatchedMessages => UnmatchedMessageCount > 0;

    public string UnmatchedBadgeText =>
        UnmatchedMessageCount == 1 ? "1 unmatched" : $"{UnmatchedMessageCount:N0} unmatched";

    public string UnmatchedTooltip => string.IsNullOrEmpty(JsonPath)
        ? $"{UnmatchedMessageCount:N0} incoming message(s) on '{Topic}' could not be parsed as a number, boolean, or state."
        : $"{UnmatchedMessageCount:N0} incoming message(s) on '{Topic}' did not match JSONPath '{JsonPath}'.";

    public string EditLabel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public string EditJsonPath
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            UpdateEditJsonPathPreview();
        }
    } = string.Empty;

    public bool IsEditJsonPathMatched
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EditJsonPathPreviewText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool HasEditJsonPathPreview => !string.IsNullOrEmpty(EditJsonPathPreviewText);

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

            if (!_isSyncingColorComponents)
            {
                SyncColorComponentsFromColor(Color);
            }

            VisualConfigChanged?.Invoke();
        }
    } = PaletteHexColors[0];

    public Color Color { get; private set; } = Color.Parse(PaletteHexColors[0]);

    public IBrush ColorBrush { get; private set; } = new SolidColorBrush(Color.Parse(PaletteHexColors[0]));

    public double ColorHue
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 0.0, 360.0);
            if (Math.Abs(field - clamped) < 0.01)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            if (!_isSyncingColorComponents)
            {
                ApplyHslToColorHex();
            }
        }
    }

    public double ColorSaturation
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 0.0, 100.0);
            if (Math.Abs(field - clamped) < 0.01)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            if (!_isSyncingColorComponents)
            {
                ApplyHslToColorHex();
            }
        }
    }

    public double ColorLightness
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, 5.0, 95.0);
            if (Math.Abs(field - clamped) < 0.01)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            if (!_isSyncingColorComponents)
            {
                ApplyHslToColorHex();
            }
        }
    }

    public string EditableColorHex
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            if (_isSyncingColorComponents)
            {
                return;
            }

            if (TryNormalizeStrictHex(next, out var normalized))
            {
                HasInvalidCustomColor = false;
                ColorHex = normalized;
            }
            else
            {
                HasInvalidCustomColor = true;
            }
        }
    } = PaletteHexColors[0];

    public bool HasInvalidCustomColor
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void SelectColor(string? hex)
    {
        if (TryNormalizeStrictHex(hex, out var normalized))
        {
            HasInvalidCustomColor = false;
            ColorHex = normalized;
        }
    }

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
            UnmatchedMessageCount++;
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

        UnmatchedMessageCount = 0;
        _ringBuffer.Add(value, timestamp);
        return true;
    }

    public void PrepareEdit(byte[]? samplePayload)
    {
        _editSamplePayload = samplePayload;
        EditLabel = Label;
        EditJsonPath = JsonPath ?? string.Empty;
        UpdateEditJsonPathPreview();
    }

    public void ApplyEdit(IReadOnlyList<PayloadChartMessageViewModel>? chartMessages = null)
    {
        var nextPath = string.IsNullOrWhiteSpace(EditJsonPath) ? null : EditJsonPath.Trim();
        var nextLabel = string.IsNullOrWhiteSpace(EditLabel)
            ? BuildDefaultLabel(Topic, nextPath)
            : EditLabel.Trim();

        var pathChanged = !string.Equals(JsonPath ?? string.Empty, nextPath ?? string.Empty, StringComparison.Ordinal);

        Label = nextLabel;

        if (!pathChanged)
        {
            return;
        }

        JsonPath = nextPath;
        _ringBuffer.Clear();
        _stateMapper.Clear();
        IsDiscreteState = false;
        UnmatchedMessageCount = 0;

        if (chartMessages is { Count: > 0 })
        {
            foreach (var msg in chartMessages)
            {
                if (!string.Equals(msg.Topic, Topic, StringComparison.Ordinal))
                {
                    continue;
                }

                TryIngest(msg.InflightItem.Payload, msg.TimestampUtc);
            }
        }

        RefreshStatsFromBuffer();
        VisualConfigChanged?.Invoke();
    }

    void UpdateEditJsonPathPreview()
    {
        if (_editSamplePayload is null || _editSamplePayload.Length == 0)
        {
            IsEditJsonPathMatched = false;
            EditJsonPathPreviewText = string.Empty;
            this.RaisePropertyChanged(nameof(HasEditJsonPathPreview));
            return;
        }

        if (string.IsNullOrWhiteSpace(EditJsonPath))
        {
            var mapper = new DiscreteStateMapper();
            if (PayloadValueExtractor.TryExtractValue(_editSamplePayload, null, mapper, out var val, out var kind, out var stateLabel))
            {
                IsEditJsonPathMatched = true;
                var valText = kind == PlottableFieldKind.Number
                    ? FormatNumeric(val)
                    : $"{stateLabel} ({val:0})";
                EditJsonPathPreviewText = $"Raw match: {valText} ({kind})";
            }
            else
            {
                IsEditJsonPathMatched = false;
                EditJsonPathPreviewText = "Raw payload is not a scalar number/state — specify a JSONPath";
            }

            this.RaisePropertyChanged(nameof(HasEditJsonPathPreview));
            return;
        }

        var result = PayloadValueExtractor.EvaluateJsonPathPreview(_editSamplePayload, EditJsonPath);
        IsEditJsonPathMatched = result.IsMatched;
        EditJsonPathPreviewText = result.DisplayText;
        this.RaisePropertyChanged(nameof(HasEditJsonPathPreview));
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
        UnmatchedMessageCount = 0;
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
        if (TryNormalizeStrictHex(hex, out var normalized))
        {
            return normalized;
        }

        return PaletteHexColors[0];
    }

    static bool TryNormalizeStrictHex(string? input, out string normalized)
    {
        normalized = PaletteHexColors[0];
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        var raw = trimmed.StartsWith('#') ? trimmed[1..] : trimmed;

        if (raw.Length == 3 && IsAllHex(raw))
        {
            normalized = $"#{char.ToUpperInvariant(raw[0])}{char.ToUpperInvariant(raw[0])}" +
                         $"{char.ToUpperInvariant(raw[1])}{char.ToUpperInvariant(raw[1])}" +
                         $"{char.ToUpperInvariant(raw[2])}{char.ToUpperInvariant(raw[2])}";
            return true;
        }

        if (raw.Length == 6 && IsAllHex(raw))
        {
            normalized = "#" + raw.ToUpperInvariant();
            return true;
        }

        return false;
    }

    static bool IsAllHex(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (!Uri.IsHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    void SyncColorComponentsFromColor(Color color)
    {
        _isSyncingColorComponents = true;
        try
        {
            var (h, s, l) = RgbToHsl(color.R, color.G, color.B);
            ColorHue = h;
            ColorSaturation = s;
            ColorLightness = l;
            EditableColorHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            HasInvalidCustomColor = false;
        }
        finally
        {
            _isSyncingColorComponents = false;
        }
    }

    void ApplyHslToColorHex()
    {
        var (r, g, b) = HslToRgb(ColorHue, ColorSaturation, ColorLightness);
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        _isSyncingColorComponents = true;
        try
        {
            EditableColorHex = hex;
            HasInvalidCustomColor = false;
            ColorHex = hex;
        }
        finally
        {
            _isSyncingColorComponents = false;
        }
    }

    static (double H, double S, double L) RgbToHsl(byte rByte, byte gByte, byte bByte)
    {
        var r = rByte / 255.0;
        var g = gByte / 255.0;
        var b = bByte / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 1e-6)
        {
            return (0.0, 0.0, l * 100.0);
        }

        var d = max - min;
        var s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

        double h;
        if (Math.Abs(max - r) < 1e-6)
        {
            h = (g - b) / d + (g < b ? 6.0 : 0.0);
        }
        else if (Math.Abs(max - g) < 1e-6)
        {
            h = (b - r) / d + 2.0;
        }
        else
        {
            h = (r - g) / d + 4.0;
        }

        return (h * 60.0, s * 100.0, l * 100.0);
    }

    static (byte R, byte G, byte B) HslToRgb(double hDeg, double sPct, double lPct)
    {
        var h = ((hDeg % 360.0) + 360.0) % 360.0 / 360.0;
        var s = Math.Clamp(sPct, 0.0, 100.0) / 100.0;
        var l = Math.Clamp(lPct, 0.0, 100.0) / 100.0;

        if (s < 1e-6)
        {
            var gray = (byte)Math.Round(l * 255.0);
            return (gray, gray, gray);
        }

        var q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
        var p = 2.0 * l - q;

        static double HueToRgb(double pVal, double qVal, double t)
        {
            if (t < 0.0)
            {
                t += 1.0;
            }

            if (t > 1.0)
            {
                t -= 1.0;
            }

            if (t < 1.0 / 6.0)
            {
                return pVal + (qVal - pVal) * 6.0 * t;
            }

            if (t < 0.5)
            {
                return qVal;
            }

            if (t < 2.0 / 3.0)
            {
                return pVal + (qVal - pVal) * (2.0 / 3.0 - t) * 6.0;
            }

            return pVal;
        }

        var r = (byte)Math.Round(HueToRgb(p, q, h + 1.0 / 3.0) * 255.0);
        var g = (byte)Math.Round(HueToRgb(p, q, h) * 255.0);
        var b = (byte)Math.Round(HueToRgb(p, q, h - 1.0 / 3.0) * 255.0);
        return (r, g, b);
    }

    static string FormatNumeric(double value) =>
        Math.Abs(value - Math.Round(value)) < 0.0005
            ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.###", CultureInfo.InvariantCulture);
}
