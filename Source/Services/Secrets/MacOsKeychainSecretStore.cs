using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

[SupportedOSPlatform("macos")]
public sealed class MacOsKeychainSecretStore(ILogger<MacOsKeychainSecretStore> logger) : ISecretStore
{
    const string SecurityFramework = "/System/Library/Frameworks/Security.framework/Security";
    const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const int ErrSecSuccess = 0;
    const int ErrSecItemNotFound = -25300;

    static readonly byte[] ServiceNameBytes = Encoding.UTF8.GetBytes("mqttMultimeter");

    readonly ILogger<MacOsKeychainSecretStore> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public bool IsAvailable => true;

    public string? UnavailableReason => null;

    public string? GetSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var accountBytes = Encoding.UTF8.GetBytes(key);
        var status = SecKeychainFindGenericPassword(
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
                _logger.LogWarning("Failed to read credential '{Key}' from macOS Keychain (OSStatus {Status}).", key, status);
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
            var findStatus = SecKeychainFindGenericPassword(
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
                status = SecKeychainAddGenericPassword(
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
                _logger.LogWarning("Failed to write credential '{Key}' to macOS Keychain (OSStatus {Status}).", key, status);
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
        var status = SecKeychainFindGenericPassword(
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
                _logger.LogWarning("Failed to locate credential '{Key}' in macOS Keychain for deletion (OSStatus {Status}).", key, status);
                return;
            }

            var deleteStatus = SecKeychainItemDelete(itemRef);
            if (deleteStatus != ErrSecSuccess && deleteStatus != ErrSecItemNotFound)
            {
                _logger.LogWarning("Failed to delete credential '{Key}' from macOS Keychain (OSStatus {Status}).", key, deleteStatus);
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

    [DllImport(SecurityFramework)]
    static extern int SecKeychainFindGenericPassword(
        nint keychainOrArray,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        out uint passwordLength,
        out nint passwordData,
        out nint itemRef);

    [DllImport(SecurityFramework)]
    static extern int SecKeychainAddGenericPassword(
        nint keychain,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        uint passwordLength,
        byte[] passwordData,
        out nint itemRef);

    [DllImport(SecurityFramework)]
    static extern int SecKeychainItemModifyAttributesAndData(
        nint itemRef,
        nint attrList,
        uint length,
        byte[] data);

    [DllImport(SecurityFramework)]
    static extern int SecKeychainItemDelete(nint itemRef);

    [DllImport(SecurityFramework)]
    static extern int SecKeychainItemFreeContent(nint attrList, nint data);

    [DllImport(CoreFoundationFramework)]
    static extern void CFRelease(nint cf);
}
