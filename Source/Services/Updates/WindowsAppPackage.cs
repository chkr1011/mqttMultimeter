using System.Runtime.InteropServices;

namespace mqttMultimeter.Services.Updates;

/// <summary>
/// Detects an MSIX installation, for example from the Microsoft Store.
/// </summary>
static class WindowsAppPackage
{
    // APPMODEL_ERROR_NO_PACKAGE: the process has no package identity.
    const int NoPackageError = 15700;

    public static bool IsCurrentProcessPackaged()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != NoPackageError;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);
}
