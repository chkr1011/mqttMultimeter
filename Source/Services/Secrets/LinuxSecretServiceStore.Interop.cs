using System.Runtime.InteropServices;

namespace mqttMultimeter.Services.Secrets;

public sealed partial class LinuxSecretServiceStore
{
    const string LibSecretName = "libsecret-1.so.0";
    const string LibGlibName = "libglib-2.0.so.0";
    const int SecretSchemaAttributeString = 0;

    [StructLayout(LayoutKind.Sequential)]
    struct SecretSchemaAttribute
    {
        public nint Name;
        public int Type;
    }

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
