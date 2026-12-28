namespace mqttMultimeter.Services.Updates;

public sealed class UpdateSettingsState
{
    public const string Key = "UpdateSettings";

    public bool CheckForUpdatesOnStartup { get; set; } = true;
}
