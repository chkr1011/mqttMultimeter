using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

[SupportedOSPlatform("macos")]
public sealed partial class MacOsKeychainSecretStore(ILogger<MacOsKeychainSecretStore> logger) : ISecretStore
{
    static readonly byte[] ServiceNameBytes = Encoding.UTF8.GetBytes("mqttMultimeter");

    readonly ILogger<MacOsKeychainSecretStore> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public bool IsAvailable => true;

    public string? UnavailableReason => null;

    public string? GetSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var accountBytes = Encoding.UTF8.GetBytes(key);
        var status = FindGenericKeychainItem(
            nint.Zero,
            (uint)ServiceNameBytes.Length,
            ServiceNameBytes,
            (uint)accountBytes.Length,
            accountBytes,
            out var passwordLength,
            out var passwordData,
            out var itemRef);

        try
        {
            if (status == ErrSecItemNotFound)
            {
                return null;
            }

            if (status != ErrSecSuccess)
            {
                _logger.LogWarning("Failed to read credential from macOS Keychain (OSStatus {Status}).", status);
                return null;
            }

            if (passwordData == nint.Zero || passwordLength == 0)
            {
                return string.Empty;
            }

            var bytes = new byte[passwordLength];
            try
            {
                Marshal.Copy(passwordData, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            if (passwordData != nint.Zero)
            {
                SecKeychainItemFreeContent(nint.Zero, passwordData);
            }

            if (itemRef != nint.Zero)
            {
                CFRelease(itemRef);
            }
        }
    }

    public void SetSecret(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        var accountBytes = Encoding.UTF8.GetBytes(key);
        var passwordBytes = Encoding.UTF8.GetBytes(value);
        var itemRef = nint.Zero;

        try
        {
            var findStatus = FindGenericKeychainItem(
                nint.Zero,
                (uint)ServiceNameBytes.Length,
                ServiceNameBytes,
                (uint)accountBytes.Length,
                accountBytes,
                out _,
                out var existingPasswordData,
                out itemRef);

            if (existingPasswordData != nint.Zero)
            {
                SecKeychainItemFreeContent(nint.Zero, existingPasswordData);
            }

            int status;
            if (findStatus == ErrSecSuccess && itemRef != nint.Zero)
            {
                status = SecKeychainItemModifyAttributesAndData(
                    itemRef,
                    nint.Zero,
                    (uint)passwordBytes.Length,
                    passwordBytes);
            }
            else
            {
                status = AddGenericKeychainItem(
                    nint.Zero,
                    (uint)ServiceNameBytes.Length,
                    ServiceNameBytes,
                    (uint)accountBytes.Length,
                    accountBytes,
                    (uint)passwordBytes.Length,
                    passwordBytes,
                    out var createdItemRef);

                if (createdItemRef != nint.Zero)
                {
                    CFRelease(createdItemRef);
                }
            }

            if (status != ErrSecSuccess)
            {
                _logger.LogWarning("Failed to write credential to macOS Keychain (OSStatus {Status}).", status);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);

            if (itemRef != nint.Zero)
            {
                CFRelease(itemRef);
            }
        }
    }

    public void DeleteSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var accountBytes = Encoding.UTF8.GetBytes(key);
        var status = FindGenericKeychainItem(
            nint.Zero,
            (uint)ServiceNameBytes.Length,
            ServiceNameBytes,
            (uint)accountBytes.Length,
            accountBytes,
            out _,
            out var passwordData,
            out var itemRef);

        try
        {
            if (status == ErrSecItemNotFound)
            {
                return;
            }

            if (status != ErrSecSuccess || itemRef == nint.Zero)
            {
                _logger.LogWarning("Failed to locate credential in macOS Keychain for deletion (OSStatus {Status}).", status);
                return;
            }

            var deleteStatus = SecKeychainItemDelete(itemRef);
            if (deleteStatus != ErrSecSuccess && deleteStatus != ErrSecItemNotFound)
            {
                _logger.LogWarning("Failed to delete credential from macOS Keychain (OSStatus {Status}).", deleteStatus);
            }
        }
        finally
        {
            if (passwordData != nint.Zero)
            {
                SecKeychainItemFreeContent(nint.Zero, passwordData);
            }

            if (itemRef != nint.Zero)
            {
                CFRelease(itemRef);
            }
        }
    }
}
