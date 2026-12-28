using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

[SupportedOSPlatform("linux")]
public sealed partial class LinuxSecretServiceStore : ISecretStore, IDisposable
{
    const string ApplicationAttributeValue = "mqttMultimeter";

    readonly ILogger<LinuxSecretServiceStore> _logger;
    readonly nint _libSecretHandle;
    readonly nint _libGlibHandle;
    readonly nint _gStrHashPtr;
    readonly nint _gStrEqualPtr;
    readonly nint _schemaPtr;
    readonly List<nint> _allocatedStrings = [];

    bool _disposed;

    public LinuxSecretServiceStore(ILogger<LinuxSecretServiceStore> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
        {
            UnavailableReason = "No active D-Bus session was detected. Install and run a Secret Service keyring (such as GNOME Keyring, KWallet, or KeePassXC) to save passwords securely.";
            return;
        }

        if (!NativeLibrary.TryLoad(LibSecretName, out _libSecretHandle))
        {
            UnavailableReason = "Linux Secret Service library (libsecret-1) is not installed. Install libsecret to save passwords securely.";
            return;
        }

        if (!NativeLibrary.TryLoad(LibGlibName, out _libGlibHandle))
        {
            NativeLibrary.Free(_libSecretHandle);
            _libSecretHandle = nint.Zero;
            UnavailableReason = "GLib (libglib-2.0) is not available. Install libsecret/glib to save passwords securely.";
            return;
        }

        _gStrHashPtr = NativeLibrary.GetExport(_libGlibHandle, "g_str_hash");
        _gStrEqualPtr = NativeLibrary.GetExport(_libGlibHandle, "g_str_equal");
        _schemaPtr = AllocateSchema();
        IsAvailable = true;
    }

    public bool IsAvailable { get; }

    public string? UnavailableReason { get; }

    public string? GetSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (!IsAvailable || _disposed)
        {
            return null;
        }

        var attributes = CreateAttributesHashTable(key, out var tempPtrs);
        var errorPtr = nint.Zero;
        var passwordPtr = nint.Zero;

        try
        {
            passwordPtr = SecretPasswordLookupVSync(_schemaPtr, attributes, nint.Zero, out errorPtr);
            if (errorPtr != nint.Zero)
            {
                LogAndFreeGError("read", errorPtr);
                return null;
            }

            return passwordPtr == nint.Zero ? null : Marshal.PtrToStringUTF8(passwordPtr);
        }
        finally
        {
            if (passwordPtr != nint.Zero)
            {
                SecretPasswordFree(passwordPtr);
            }

            if (attributes != nint.Zero)
            {
                GHashTableUnref(attributes);
            }

            FreeStrings(tempPtrs);
        }
    }

    public void SetSecret(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        if (!IsAvailable || _disposed)
        {
            return;
        }

        var attributes = CreateAttributesHashTable(key, out var tempPtrs);
        var errorPtr = nint.Zero;

        try
        {
            var label = $"mqttMultimeter ({key})";
            var success = SecretPasswordStoreVSync(_schemaPtr, attributes, "default", label, value, nint.Zero, out errorPtr);
            if (!success || errorPtr != nint.Zero)
            {
                LogAndFreeGError("write", errorPtr);
            }
        }
        finally
        {
            if (attributes != nint.Zero)
            {
                GHashTableUnref(attributes);
            }

            FreeStrings(tempPtrs);
        }
    }

    public void DeleteSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (!IsAvailable || _disposed)
        {
            return;
        }

        var attributes = CreateAttributesHashTable(key, out var tempPtrs);
        var errorPtr = nint.Zero;

        try
        {
            SecretPasswordClearVSync(_schemaPtr, attributes, nint.Zero, out errorPtr);
            if (errorPtr != nint.Zero)
            {
                LogAndFreeGError("delete", errorPtr);
            }
        }
        finally
        {
            if (attributes != nint.Zero)
            {
                GHashTableUnref(attributes);
            }

            FreeStrings(tempPtrs);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_schemaPtr != nint.Zero)
        {
            Marshal.FreeHGlobal(_schemaPtr);
        }

        FreeStrings(_allocatedStrings);
        _allocatedStrings.Clear();

        if (_libSecretHandle != nint.Zero)
        {
            NativeLibrary.Free(_libSecretHandle);
        }

        if (_libGlibHandle != nint.Zero)
        {
            NativeLibrary.Free(_libGlibHandle);
        }
    }

    nint AllocateSchema()
    {
        var schemaNamePtr = AllocateUtf8("org.mqttMultimeter.Secret");
        var attrAppNamePtr = AllocateUtf8("application");
        var attrKeyNamePtr = AllocateUtf8("key");

        var schema = new SecretSchema
        {
            Name = schemaNamePtr,
            Flags = 0,
            Attr0 = new SecretSchemaAttribute { Name = attrAppNamePtr, Type = SecretSchemaAttributeString },
            Attr1 = new SecretSchemaAttribute { Name = attrKeyNamePtr, Type = SecretSchemaAttributeString }
        };

        var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<SecretSchema>());
        Marshal.StructureToPtr(schema, ptr, false);
        return ptr;
    }

    nint CreateAttributesHashTable(string key, out List<nint> allocated)
    {
        var hashTable = GHashTableNew(_gStrHashPtr, _gStrEqualPtr);

        var appKey = Marshal.StringToCoTaskMemUTF8("application");
        var appValue = Marshal.StringToCoTaskMemUTF8(ApplicationAttributeValue);
        var secretKey = Marshal.StringToCoTaskMemUTF8("key");
        var secretValue = Marshal.StringToCoTaskMemUTF8(key);

        allocated = [appKey, appValue, secretKey, secretValue];

        GHashTableInsert(hashTable, appKey, appValue);
        GHashTableInsert(hashTable, secretKey, secretValue);

        return hashTable;
    }

    nint AllocateUtf8(string value)
    {
        var ptr = Marshal.StringToCoTaskMemUTF8(value);
        _allocatedStrings.Add(ptr);
        return ptr;
    }

    static void FreeStrings(List<nint> pointers)
    {
        foreach (var ptr in pointers)
        {
            if (ptr != nint.Zero)
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }
    }

    void LogAndFreeGError(string operation, nint errorPtr)
    {
        if (errorPtr == nint.Zero)
        {
            return;
        }

        try
        {
            var error = Marshal.PtrToStructure<GError>(errorPtr);
            var message = error.Message != nint.Zero ? Marshal.PtrToStringUTF8(error.Message) : "Unknown error";
            _logger.LogWarning("Failed to {Operation} credential in Linux Secret Service: {Message} (code {Code}).", operation, message, error.Code);
        }
        finally
        {
            GErrorFree(errorPtr);
        }
    }
}
