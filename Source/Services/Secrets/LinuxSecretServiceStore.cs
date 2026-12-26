using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Secrets;

[SupportedOSPlatform("linux")]
public sealed class LinuxSecretServiceStore : ISecretStore, IDisposable
{
    const string LibSecretName = "libsecret-1.so.0";
    const string LibGlibName = "libglib-2.0.so.0";
    const string ApplicationAttributeValue = "mqttMultimeter";
    const int SecretSchemaAttributeString = 0;

    readonly ILogger<LinuxSecretServiceStore> _logger;
    readonly nint _libSecretHandle;
    readonly nint _libGlibHandle;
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
                LogAndFreeGError("read", key, errorPtr);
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
                LogAndFreeGError("write", key, errorPtr);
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
                LogAndFreeGError("delete", key, errorPtr);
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
        allocated = [];

        var strHashPtr = NativeLibrary.GetExport(_libGlibHandle, "g_str_hash");
        var strEqualPtr = NativeLibrary.GetExport(_libGlibHandle, "g_str_equal");
        var hashTable = GHashTableNew(strHashPtr, strEqualPtr);

        var appKey = Marshal.StringToCoTaskMemUTF8("application");
        var appValue = Marshal.StringToCoTaskMemUTF8(ApplicationAttributeValue);
        var secretKey = Marshal.StringToCoTaskMemUTF8("key");
        var secretValue = Marshal.StringToCoTaskMemUTF8(key);

        allocated.Add(appKey);
        allocated.Add(appValue);
        allocated.Add(secretKey);
        allocated.Add(secretValue);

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

    void LogAndFreeGError(string operation, string key, nint errorPtr)
    {
        if (errorPtr == nint.Zero)
        {
            return;
        }

        try
        {
            var error = Marshal.PtrToStructure<GError>(errorPtr);
            var message = error.Message != nint.Zero ? Marshal.PtrToStringUTF8(error.Message) : "Unknown error";
            _logger.LogWarning("Failed to {Operation} credential '{Key}' in Linux Secret Service: {Message} (code {Code}).", operation, key, message, error.Code);
        }
        finally
        {
            GErrorFree(errorPtr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecretSchemaAttribute
    {
        public nint Name;
        public int Type;
    }

    // Matches libsecret's SecretSchema (name, flags, attributes[32], reserved, reserved1..reserved7).
    [StructLayout(LayoutKind.Sequential)]
    struct SecretSchema
    {
        public nint Name;
        public int Flags;
        public SecretSchemaAttribute Attr0;
        public SecretSchemaAttribute Attr1;
        public SecretSchemaAttribute Attr2;
        public SecretSchemaAttribute Attr3;
        public SecretSchemaAttribute Attr4;
        public SecretSchemaAttribute Attr5;
        public SecretSchemaAttribute Attr6;
        public SecretSchemaAttribute Attr7;
        public SecretSchemaAttribute Attr8;
        public SecretSchemaAttribute Attr9;
        public SecretSchemaAttribute Attr10;
        public SecretSchemaAttribute Attr11;
        public SecretSchemaAttribute Attr12;
        public SecretSchemaAttribute Attr13;
        public SecretSchemaAttribute Attr14;
        public SecretSchemaAttribute Attr15;
        public SecretSchemaAttribute Attr16;
        public SecretSchemaAttribute Attr17;
        public SecretSchemaAttribute Attr18;
        public SecretSchemaAttribute Attr19;
        public SecretSchemaAttribute Attr20;
        public SecretSchemaAttribute Attr21;
        public SecretSchemaAttribute Attr22;
        public SecretSchemaAttribute Attr23;
        public SecretSchemaAttribute Attr24;
        public SecretSchemaAttribute Attr25;
        public SecretSchemaAttribute Attr26;
        public SecretSchemaAttribute Attr27;
        public SecretSchemaAttribute Attr28;
        public SecretSchemaAttribute Attr29;
        public SecretSchemaAttribute Attr30;
        public SecretSchemaAttribute Attr31;
        public int Reserved;
        public nint Reserved1;
        public nint Reserved2;
        public nint Reserved3;
        public nint Reserved4;
        public nint Reserved5;
        public nint Reserved6;
        public nint Reserved7;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GError
    {
        public uint Domain;
        public int Code;
        public nint Message;
    }

    [DllImport(LibSecretName, EntryPoint = "secret_password_storev_sync")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SecretPasswordStoreVSync(
        nint schema,
        nint attributes,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string label,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string password,
        nint cancellable,
        out nint error);

    [DllImport(LibSecretName, EntryPoint = "secret_password_lookupv_sync")]
    static extern nint SecretPasswordLookupVSync(
        nint schema,
        nint attributes,
        nint cancellable,
        out nint error);

    [DllImport(LibSecretName, EntryPoint = "secret_password_clearv_sync")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SecretPasswordClearVSync(
        nint schema,
        nint attributes,
        nint cancellable,
        out nint error);

    [DllImport(LibSecretName, EntryPoint = "secret_password_free")]
    static extern void SecretPasswordFree(nint password);

    [DllImport(LibGlibName, EntryPoint = "g_hash_table_new")]
    static extern nint GHashTableNew(nint hashFunc, nint keyEqualFunc);

    [DllImport(LibGlibName, EntryPoint = "g_hash_table_insert")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GHashTableInsert(nint hashTable, nint key, nint value);

    [DllImport(LibGlibName, EntryPoint = "g_hash_table_unref")]
    static extern void GHashTableUnref(nint hashTable);

    [DllImport(LibGlibName, EntryPoint = "g_error_free")]
    static extern void GErrorFree(nint error);
}
