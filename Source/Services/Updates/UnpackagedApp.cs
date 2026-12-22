namespace mqttMultimeter.Services.Updates;

/// <summary>
/// For platforms without a package that updates the app, like the zip files or the dmg.
/// </summary>
public sealed class UnpackagedApp : IAppPackage
{
    public bool IsPackaged => false;
}
