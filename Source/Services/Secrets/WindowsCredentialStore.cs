using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

[SupportedOSPlatform("windows")]
public sealed partial class WindowsCredentialStore(ILogger<WindowsCredentialStore> logger) : ISecretStore
{
    const string TargetPrefix = "mqttMultimeter:";

    readonly ILogger<WindowsCredentialStore> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public bool IsAvailable => true;

    public string? UnavailableReason => null;

    public string? GetSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var targetName = BuildTargetName(key);
        if (!CredReadW(targetName, CredTypeGeneric, 0, out var credentialPtr))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound)
            {
                _logger.LogWarning("Failed to read credential from Windows Credential Manager (Win32 error {Error}).", error);
            }

            return null;
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(credentialPtr);
            if (credential.CredentialBlob == nint.Zero || credential.CredentialBlobSize == 0)
            {
                return string.Empty;
            }

            var bytes = new byte[credential.CredentialBlobSize];
            try
            {
                Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            CredFree(credentialPtr);
        }
    }

    public void SetSecret(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        var bytes = Encoding.UTF8.GetBytes(value);
        var blobPtr = Marshal.AllocHGlobal(bytes.Length);

        try
        {
            Marshal.Copy(bytes, 0, blobPtr, bytes.Length);

            var credential = new NativeCredential
            {
                Type = CredTypeGeneric,
                TargetName = BuildTargetName(key),
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blobPtr,
                Persist = CredPersistLocalMachine,
                UserName = Environment.UserName
            };

            if (!CredWriteW(ref credential, 0))
            {
                var error = Marshal.GetLastWin32Error();
                _logger.LogWarning("Failed to write credential to Windows Credential Manager (Win32 error {Error}).", error);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            Marshal.FreeHGlobal(blobPtr);
        }
    }

    public void DeleteSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (!CredDeleteW(BuildTargetName(key), CredTypeGeneric, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound)
            {
                _logger.LogWarning("Failed to delete credential from Windows Credential Manager (Win32 error {Error}).", error);
            }
        }
    }

    static string BuildTargetName(string key) => TargetPrefix + key;
}
