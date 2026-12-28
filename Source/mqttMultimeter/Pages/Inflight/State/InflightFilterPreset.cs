using mqttMultimeter.Pages.Inflight.Filtering;

namespace mqttMultimeter.Pages.Inflight.State;

public sealed class InflightFilterPreset
{
    public string Name { get; set; } = string.Empty;

    public InflightFilterCriteria Criteria { get; set; } = new();

    public InflightFilterPreset Clone()
    {
        return new InflightFilterPreset
        {
            Name = Name,
            Criteria = Criteria.Clone()
        };
    }
}
