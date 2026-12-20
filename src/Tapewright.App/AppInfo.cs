using System.Reflection;
using System.Runtime.InteropServices;

namespace Tapewright.App;

/// <summary>What the app knows about itself.</summary>
public static partial class AppInfo
{
    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    /// <summary>Gets the version, as in "0.2.0-beta.1".</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";

    /// <summary>Gets a value indicating whether Windows installed the app as a package, as the Microsoft Store does.</summary>
    public static bool IsInstalled { get; } = IsPackaged();

    /// <summary>Returns a document that comes with the app, or null if this build has none.</summary>
    public static FileInfo? Document(string name) =>
        new FileInfo(Path.Combine(AppContext.BaseDirectory, name)) is { Exists: true } file ? file : null;

    private static bool IsPackaged()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) != NoPackage;
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetCurrentPackageFullName(ref uint length, nint name);
}
