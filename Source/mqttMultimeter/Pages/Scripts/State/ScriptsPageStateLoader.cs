using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.State;

public static class ScriptsPageStateLoader
{
    public static void Apply(ScriptsPageViewModel target, ScriptsPageState? state)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (state is null)
        {
            target.AddFromTemplate(ScriptTemplateLibrary.All[0]);
            return;
        }

        foreach (var scriptState in state.Scripts)
        {
            var id = scriptState.Id == Guid.Empty ? Guid.NewGuid() : scriptState.Id;
            var item = new ScriptItemViewModel(target, id)
            {
                Name = scriptState.Name ?? "Untitled",
                Code = scriptState.Code ?? string.Empty,
                HookType = scriptState.HookType,
                IsEnabled = scriptState.IsEnabled,
                TopicFilter = scriptState.TopicFilter ?? string.Empty,
                SampleTopic = scriptState.SampleTopic ?? "sensors/demo/telemetry",
                SamplePayload = scriptState.SamplePayload ?? """{"temperature": 21.5}""",
                SampleIsHex = scriptState.SampleIsHex,
                SampleResponseTopic = scriptState.SampleResponseTopic ?? string.Empty
            };

            target.RegisterLoadedItem(item);
        }
    }
}
