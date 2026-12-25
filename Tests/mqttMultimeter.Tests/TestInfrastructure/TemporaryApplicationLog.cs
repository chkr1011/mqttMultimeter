using mqttMultimeter.Logging;

namespace mqttMultimeter.Tests.TestInfrastructure;

/// <summary>
/// A log without a file, for view models which need one.
/// </summary>
public sealed class TemporaryApplicationLog : IDisposable
{
    readonly TemporaryDirectory _directory = new();

    public TemporaryApplicationLog()
    {
        Log = new ApplicationLog(new LoggingSettings { FileEnabled = false }, _directory.Path);
    }

    public ApplicationLog Log { get; }

    public void Dispose()
    {
        Log.Dispose();
        _directory.Dispose();
    }
}
