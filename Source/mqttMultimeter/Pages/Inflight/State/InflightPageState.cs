namespace mqttMultimeter.Pages.Inflight.State;

public sealed class InflightPageState
{
    public const string Key = "InflightPage";

    public bool ShowPublishedMessages { get; set; } = true;

    public List<InflightFilterPreset> FilterPresets { get; set; } = [];
}
