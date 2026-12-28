using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

public sealed class OsSecretStore : ISecretStore, IDisposable
{
    readonly ISecretStore _inner;

    public OsSecretStore(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);

        if (OperatingSystem.IsWindows())
        {
            _inner = new WindowsCredentialStore(loggerFactory.CreateLogger<WindowsCredentialStore>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            _inner = new MacOsKeychainSecretStore(loggerFactory.CreateLogger<MacOsKeychainSecretStore>());
        }
        else if (OperatingSystem.IsLinux())
        {
            _inner = new LinuxSecretServiceStore(loggerFactory.CreateLogger<LinuxSecretServiceStore>());
        }
        else
        {
            _inner = NullSecretStore.Instance;
        }
    }

    public bool IsAvailable => _inner.IsAvailable;

    public string? UnavailableReason => _inner.UnavailableReason;

    public string? GetSecret(string key) => _inner.GetSecret(key);

    public void SetSecret(string key, string value) => _inner.SetSecret(key, value);

    public void DeleteSecret(string key) => _inner.DeleteSecret(key);

    public void Dispose()
    {
        if (_inner is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
