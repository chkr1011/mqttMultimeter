namespace mqttMultimeter.Services.Updates;

/// <summary>
/// For platforms where the app is only distributed as plain files.
/// </summary>
public sealed class UnpackagedApp : IAppPackage
{
    public bool IsPackaged => false;
}
