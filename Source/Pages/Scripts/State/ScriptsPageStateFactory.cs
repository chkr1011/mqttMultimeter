namespace mqttMultimeter.Pages.Scripts.State;

public static class ScriptsPageStateFactory
{
    public static ScriptsPageState Create(ScriptsPageViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        var state = new ScriptsPageState();

        foreach (var item in viewModel.Items.Collection)
        {
            state.Scripts.Add(new ScriptState
            {
                Id = item.Id,
                Name = item.Name,
                Code = item.Code,
                HookType = item.HookType,
                IsEnabled = item.IsEnabled,
                TopicFilter = item.TopicFilter,
                SampleTopic = item.SampleTopic,
                SamplePayload = item.SamplePayload,
                SampleIsHex = item.SampleIsHex,
                SampleResponseTopic = item.SampleResponseTopic
            });
        }

        return state;
    }
}
