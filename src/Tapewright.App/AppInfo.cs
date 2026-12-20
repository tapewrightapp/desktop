using System.Reflection;

namespace Tapewright.App;

/// <summary>What the app says about itself.</summary>
public static class AppInfo
{
    /// <summary>Gets the version, as in "0.2.0-beta.1".</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";
}
