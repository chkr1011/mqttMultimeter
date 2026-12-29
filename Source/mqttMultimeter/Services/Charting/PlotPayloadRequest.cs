using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Services.Charting;

public sealed record PlotPayloadRequest(
    string Topic,
    string? JsonPath,
    IReadOnlyList<(DateTime Timestamp, byte[] Payload)>? SeedHistory = null,
    PlottableFieldKind? HintKind = null,
    ChartYAxis Axis = ChartYAxis.Left,
    bool ActivatePage = true);

public sealed class PlottableFieldChoiceViewModel : BaseViewModel
{
    public PlottableFieldChoiceViewModel(DiscoveredPlottableField field, bool isSelected = false)
    {
        Field = field;
        IsSelected = isSelected;
    }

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
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool UseRightAxis
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
