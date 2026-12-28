using System.Runtime.InteropServices;

namespace Marevo.Core;

/// <summary>Instalado pela Microsoft Store (MSIX): a Store cuida das atualizações.</summary>
public static class Package
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetCurrentPackageFullName(ref int length, char[] name);

    public static bool Store { get; } = Check();

    static bool Check()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != 15700; // APPMODEL_ERROR_NO_PACKAGE
    }
}
