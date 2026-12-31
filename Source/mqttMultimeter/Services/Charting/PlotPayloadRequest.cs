using mqttMultimeter.Common;
using MQTTnet;
using ReactiveUI;

namespace mqttMultimeter.Services.Charting;

public sealed record PlotTargetChartOption(Guid? ChartId, string DisplayName, bool IsCreateNew = false)
{
    public static PlotTargetChartOption CreateNew() => new(null, "+ Create new chart…", IsCreateNew: true);
}

public sealed record PlotPayloadRequest(
    string Topic,
    string? JsonPath,
    IReadOnlyList<(DateTime Timestamp, byte[] Payload)>? SeedHistory = null,
    PlottableFieldKind? HintKind = null,
    ChartYAxis Axis = ChartYAxis.Left,
    bool ActivatePage = true,
    string? CustomLabel = null,
    Guid? TargetChartId = null,
    string? NewChartName = null,
    IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? SeedMessages = null);

public sealed class PlottableFieldChoiceViewModel : BaseViewModel
{
    public PlottableFieldChoiceViewModel(DiscoveredPlottableField field, bool isSelected = false)
    {
        Field = field;
        IsSelected = isSelected;
    }

    public event Action? SelectionChanged;

    public DiscoveredPlottableField Field { get; }

    public string JsonPath => Field.JsonPath;

    public string DisplayName => Field.DisplayName;

    public string PreviewValue => Field.PreviewValue;

    public string KindLabel => Field.Kind switch
    {
        PlottableFieldKind.Boolean => "Bool",
        PlottableFieldKind.DiscreteState => "State",
        _ => "Num"
    };

    public bool IsSelected
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            SelectionChanged?.Invoke();
        }
    }

    public bool UseRightAxis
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
        }
    }

    public string AxisBadgeText => UseRightAxis ? "Y2 (R)" : "Y1 (L)";

    public void ToggleAxis() => UseRightAxis = !UseRightAxis;
}
