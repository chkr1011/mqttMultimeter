namespace mqttMultimeter.Services.Updates;

/// <summary>
/// Tells whether the running app was installed as a package of the operating system.
/// </summary>
public interface IAppPackage
{
    bool IsPackaged { get; }
}
