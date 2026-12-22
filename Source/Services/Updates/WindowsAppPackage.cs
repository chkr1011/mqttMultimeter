using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace mqttMultimeter.Services.Updates;

/// <summary>
/// Detects an MSIX installation, for example from the Microsoft Store.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAppPackage : IAppPackage
{
    // APPMODEL_ERROR_NO_PACKAGE: the process has no package identity.
    const int NoPackageError = 15700;

    public WindowsAppPackage()
    {
        var length = 0;
        IsPackaged = GetCurrentPackageFullName(ref length, null) != NoPackageError;
    }

    public bool IsPackaged { get; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);
}
