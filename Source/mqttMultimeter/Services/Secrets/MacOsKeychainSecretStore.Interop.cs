using System.Runtime.InteropServices;

namespace mqttMultimeter.Services.Secrets;

public sealed partial class MacOsKeychainSecretStore
{
    const string SecurityFramework = "/System/Library/Frameworks/Security.framework/Security";
    const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const int ErrSecSuccess = 0;
    const int ErrSecItemNotFound = -25300;

    [DllImport(SecurityFramework, EntryPoint = "SecKeychainFindGenericPassword")]
    static extern int FindGenericKeychainItem(
        nint keychainOrArray,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        out uint passwordLength,
        out nint passwordData,
        out nint itemRef);

    [DllImport(SecurityFramework, EntryPoint = "SecKeychainAddGenericPassword")]
    static extern int AddGenericKeychainItem(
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
