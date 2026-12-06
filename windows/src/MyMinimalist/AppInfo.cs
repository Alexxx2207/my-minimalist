using System;
using System.IO;

namespace MyMinimalist;

internal static class AppInfo
{
    public const string ServiceName = "MyMinimalist";
    public const string DisplayName = "my minimalist";
    public const string PipeName = "MyMinimalist";

    /// <summary>HKLM key for the service's state: a copy of the rules, the clock state, which policy entries are ours.</summary>
    public const string StateKey = @"SOFTWARE\MyMinimalist";

    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static string InstallDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MyMinimalist");

    public static string InstalledExe { get; } = Path.Combine(InstallDir, "MyMinimalist.exe");

    /// <summary>The service's data folder: SYSTEM can write, everyone else only read.</summary>
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MyMinimalist");

    /// <summary>The window and tray agent keep their log here, per user.</summary>
    public static string UserDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyMinimalist");
}
