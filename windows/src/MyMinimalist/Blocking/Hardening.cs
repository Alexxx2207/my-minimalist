using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace MyMinimalist.Blocking;

/// <summary>
/// Makes the service hard to switch off. Runs as SYSTEM, inside the service.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Its access list lets administrators start the service and read its status, but not stop, pause,
/// reconfigure or delete it. Only SYSTEM can: the service itself, when uninstalling is allowed.</item>
/// <item>If its process is killed, Windows starts it again within seconds.</item>
/// <item>It is registered to run in safe mode too.</item>
/// <item>If its start type or program path is changed in the registry, they're put back.</item>
/// </list>
/// </remarks>
internal static class Hardening
{
    // SDDL rights: CC query config, DC change config, LC query status, SW enumerate dependents, RP start, WP stop,
    // DT pause, LO interrogate, CR user-defined control, SD delete, RC read permissions, WD/WO change permissions/owner.
    private const string LockedSddl =
        "D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)" + // SYSTEM: everything
        "(A;;CCLCSWRPLOCRRC;;;BA)" +               // Administrators: look and start, nothing else
        "(A;;CCLCSWRPLOCRRC;;;IU)" +               // signed-in users: the same, so the tray agent can restart it
        "(A;;CCLCSWLOCRRC;;;SU)";

    /// <summary>Windows' default for a new service.</summary>
    private const string DefaultSddl =
        "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)";

    private const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\" + AppInfo.ServiceName;
    private const string SafeBootKey = @"SYSTEM\CurrentControlSet\Control\SafeBoot\";

    public static string ServiceCommandLine => $"\"{AppInfo.InstalledExe}\" --service";

    public static void Apply()
    {
        Sc("sdset", AppInfo.ServiceName, LockedSddl);
        Sc("failure", AppInfo.ServiceName, "reset=", "86400", "actions=", "restart/2000/restart/2000/restart/2000");
        Sc("failureflag", AppInfo.ServiceName, "1");
        HealConfig();
    }

    /// <summary>Undoes <see cref="Apply"/> so an administrator can stop and delete the service. Only once no rules exist.</summary>
    public static void Release()
    {
        Sc("sdset", AppInfo.ServiceName, DefaultSddl);
        SetSafeBoot(false);
    }

    /// <summary>Puts back the start type, program path and safe-mode entries if someone changed them.</summary>
    public static void HealConfig()
    {
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(ServiceKey);
            if (key.GetValue("Start") is not int start || start != 2)
            {
                key.SetValue("Start", 2, RegistryValueKind.DWord);
                Log.Warn("Service start type was changed; set back to automatic.");
            }
            if (!string.Equals(key.GetValue("ImagePath") as string, ServiceCommandLine, StringComparison.OrdinalIgnoreCase))
            {
                key.SetValue("ImagePath", ServiceCommandLine, RegistryValueKind.ExpandString);
                Log.Warn("Service program path was changed; set back.");
            }
            // Present if the key had to be recreated after being deleted.
            if (key.GetValue("Type") is null) key.SetValue("Type", 0x10, RegistryValueKind.DWord);
            if (key.GetValue("ErrorControl") is null) key.SetValue("ErrorControl", 1, RegistryValueKind.DWord);
            if (key.GetValue("ObjectName") is null) key.SetValue("ObjectName", "LocalSystem", RegistryValueKind.String);
            SetSafeBoot(true);
        }
        catch (Exception e)
        {
            Log.Warn("Couldn't check the service configuration: " + e.Message);
        }
    }

    /// <summary>Deletes program files left behind by an update (they were in use at the time).</summary>
    public static void CleanUpOldFiles()
    {
        try
        {
            if (!Directory.Exists(AppInfo.InstallDir)) return;
            foreach (var file in Directory.EnumerateFiles(AppInfo.InstallDir, "*.old"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                    // still in use: next time
                }
            }
        }
        catch (Exception)
        {
            // nothing to clean
        }
    }

    private static void SetSafeBoot(bool on)
    {
        foreach (var mode in new[] { "Minimal", "Network" })
        {
            var path = SafeBootKey + mode + @"\" + AppInfo.ServiceName;
            if (on)
            {
                using var key = Registry.LocalMachine.CreateSubKey(path);
                if (key.GetValue(null) as string != "Service") key.SetValue(null, "Service");
            }
            else
            {
                Registry.LocalMachine.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            }
        }
    }

    /// <summary>Runs sc.exe, the standard tool for service settings.</summary>
    public static int Sc(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(15_000);
        if (process.ExitCode != 0)
        {
            Log.Warn($"sc {string.Join(' ', arguments)} failed ({process.ExitCode}): {output.Trim()}");
        }
        return process.ExitCode;
    }
}
