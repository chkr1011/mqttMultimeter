namespace mqttMultimeter.Services.Scripting;

public enum ScriptHookType
{
    Workflow = 0,
    PayloadDecoder = 1,
    PublishPreProcessor = 2,
    AutoResponder = 3
}
