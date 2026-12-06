using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.Json.Nodes;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using MyMinimalist.Blocking;
using MyMinimalist.Ipc;

namespace MyMinimalist.Setup;

/// <summary>
/// Installs into Program Files and registers the service, or removes everything again. Both need administrator rights
/// and ask for them. Removal goes through the service, which refuses while any rule exists.
/// </summary>
internal static class Installer
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + AppInfo.ServiceName;
    private const int ErrorCancelled = 1223; // the user said no to the administrator prompt

    private static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppInfo.DisplayName + ".lnk");

    /// <summary>Runs this program again as administrator with <paramref name="arguments"/> and waits. Returns its exit code.</summary>
    public static int RunElevated(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
            })!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            return ErrorCancelled;
        }
    }

    public static int Install(bool quiet)
    {
        if (!Native.IsElevated()) return RunElevated("--install" + (quiet ? " --quiet" : ""));
        Log.Init(Path.Combine(AppInfo.UserDir, "install.log"));
        try
        {
            var updated = CopyFiles();
            if (!ServiceControl.Exists())
            {
                Check(Hardening.Sc("create", AppInfo.ServiceName,
                    "binPath=", Hardening.ServiceCommandLine,
                    "start=", "auto",
                    "DisplayName=", AppInfo.DisplayName), "register the service");
                Hardening.Sc("description", AppInfo.ServiceName,
                    "Blocks websites and YouTube channels on a schedule or for good. Can't be stopped while rules exist.");
            }

            using (var service = new ServiceController(AppInfo.ServiceName))
            {
                if (service.Status == ServiceControllerStatus.Stopped)
                {
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }
                else if (updated)
                {
                    // The running service still has the old program open. It restarts itself, and Windows starts
                    // the new one in its place.
                    ServiceClient.Call(new JsonObject { ["op"] = "restart" });
                }
            }

            using (var run = Registry.LocalMachine.CreateSubKey(RunKey))
            {
                run.SetValue(AppInfo.ServiceName, $"\"{AppInfo.InstalledExe}\" --tray");
            }
            RegisterUninstaller();
            CreateShortcut();
            Log.Info($"Installed {AppInfo.Version}.");
            if (!quiet)
            {
                Tell("my minimalist is installed. It's in the Start menu, and its icon sits in the notification area.");
            }
            return 0;
        }
        catch (Exception e)
        {
            Log.Error("Install failed", e);
            if (!quiet) Tell("my minimalist couldn't be installed: " + e.Message, MessageBoxIcon.Error);
            return 1;
        }
    }

    public static int Uninstall(bool quiet)
    {
        if (!Native.IsElevated()) return RunElevated("--uninstall" + (quiet ? " --quiet" : ""));
        Log.Init(Path.Combine(AppInfo.UserDir, "install.log"));
        try
        {
            if (ServiceControl.Exists())
            {
                var reply = ServiceClient.Call(new JsonObject { ["op"] = "release" });
                if (reply is null && ServiceControl.TryStart(TimeSpan.FromSeconds(20)))
                {
                    Thread.Sleep(1000);
                    reply = ServiceClient.Call(new JsonObject { ["op"] = "release" });
                }
                if (reply is null)
                {
                    if (!quiet) Tell("The blocking service isn't responding, so it can't be removed. Restart the computer and try again.", MessageBoxIcon.Warning);
                    return 1;
                }
                if ((bool?)reply["ok"] != true)
                {
                    if (!quiet) Tell((string?)reply["error"] ?? "my minimalist can't be removed right now.", MessageBoxIcon.Information);
                    return 1;
                }

                using (var service = new ServiceController(AppInfo.ServiceName))
                {
                    if (service.Status != ServiceControllerStatus.Stopped)
                    {
                        service.Stop();
                        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    }
                }
                Hardening.Sc("delete", AppInfo.ServiceName);
            }

            StopOtherInstances();
            using (var run = Registry.LocalMachine.OpenSubKey(RunKey, writable: true))
            {
                run?.DeleteValue(AppInfo.ServiceName, throwOnMissingValue: false);
            }
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            Registry.LocalMachine.DeleteSubKeyTree(AppInfo.StateKey, throwOnMissingSubKey: false);
            if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
            RemoveProgramFolder();
            Log.Info("Uninstalled.");
            if (!quiet) Tell("my minimalist has been removed.");
            return 0;
        }
        catch (Exception e)
        {
            Log.Error("Uninstall failed", e);
            if (!quiet) Tell("my minimalist couldn't be removed: " + e.Message, MessageBoxIcon.Error);
            return 1;
        }
    }

    /// <summary>
    /// Copies this program into Program Files. Files in use (the running service) are renamed out of the way first,
    /// which Windows allows, and deleted by the service on its next start. True if an older copy was replaced.
    /// </summary>
    private static bool CopyFiles()
    {
        var source = Environment.ProcessPath!;
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(AppInfo.InstalledExe), StringComparison.OrdinalIgnoreCase))
        {
            return false; // running the installed copy: nothing to copy
        }
        Directory.CreateDirectory(AppInfo.InstallDir);
        var replaced = File.Exists(AppInfo.InstalledExe);

        var files = new List<(string From, string To)> { (source, AppInfo.InstalledExe) };
        var sourceDir = Path.GetDirectoryName(source)!;
        if (File.Exists(Path.Combine(sourceDir, "MyMinimalist.dll")))
        {
            // A build that isn't a single file: bring the libraries along. Only this folder, never subfolders.
            var extensions = new[] { ".dll", ".json", ".pdb" };
            files.AddRange(Directory.EnumerateFiles(sourceDir)
                .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .Select(f => (f, Path.Combine(AppInfo.InstallDir, Path.GetFileName(f)))));
        }

        foreach (var (from, to) in files)
        {
            MoveAside(to);
            File.Copy(from, to, overwrite: true);
        }
        return replaced;
    }

    private static void MoveAside(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Move(path, $"{path}.{DateTime.UtcNow.Ticks}.old");
        }
    }

    private static void RegisterUninstaller()
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppInfo.DisplayName);
        key.SetValue("DisplayVersion", AppInfo.Version);
        key.SetValue("Publisher", AppInfo.DisplayName);
        key.SetValue("DisplayIcon", AppInfo.InstalledExe);
        key.SetValue("InstallLocation", AppInfo.InstallDir);
        key.SetValue("UninstallString", $"\"{AppInfo.InstalledExe}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{AppInfo.InstalledExe}\" --uninstall --quiet");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        var sizeKb = Directory.EnumerateFiles(AppInfo.InstallDir).Sum(f => new FileInfo(f).Length) / 1024;
        key.SetValue("EstimatedSize", (int)Math.Min(sizeKb, int.MaxValue), RegistryValueKind.DWord);
    }

    private static void CreateShortcut()
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic link = shell.CreateShortcut(ShortcutPath);
                link.TargetPath = AppInfo.InstalledExe;
                link.WorkingDirectory = AppInfo.InstallDir;
                link.Description = "Block websites on a schedule or for good";
                link.Save();
                Marshal.FinalReleaseComObject(link);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (Exception e)
        {
            Log.Warn("Couldn't create the Start menu shortcut: " + e.Message);
        }
    }

    /// <summary>Closes the window and tray agent in every session, so their program files can be removed.</summary>
    private static void StopOtherInstances()
    {
        var self = Environment.ProcessId;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppInfo.InstalledExe)))
        {
            using (process)
            {
                if (process.Id == self) continue;
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception e)
                {
                    Log.Warn($"Couldn't close process {process.Id}: {e.Message}");
                }
            }
        }
    }

    /// <summary>Deletes Program Files\MyMinimalist; if this program runs from there, a moment after it exits.</summary>
    private static void RemoveProgramFolder()
    {
        if (!Directory.Exists(AppInfo.InstallDir)) return;
        var runningFromThere = Environment.ProcessPath!.StartsWith(AppInfo.InstallDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (!runningFromThere)
        {
            Directory.Delete(AppInfo.InstallDir, recursive: true);
            return;
        }
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            $"/c ping -n 4 127.0.0.1 > nul & rmdir /s /q \"{AppInfo.InstallDir}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }

    private static void Check(int exitCode, string what)
    {
        if (exitCode != 0) throw new InvalidOperationException($"Couldn't {what} (sc.exe exit code {exitCode}).");
    }

    private static void Tell(string message, MessageBoxIcon icon = MessageBoxIcon.Information) =>
        MessageBox.Show(message, AppInfo.DisplayName, MessageBoxButtons.OK, icon);
}
