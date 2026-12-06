using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using MyMinimalist.Core;

namespace MyMinimalist.Blocking;

/// <summary>
/// Keeps this app's section of the hosts file in step with what's blocked. Every browser and app on the computer
/// asks Windows for addresses, and Windows looks in the hosts file first, so a blocked site resolves to nowhere.
/// </summary>
internal sealed class HostsWriter : IDisposable
{
    private FileSystemWatcher? watcher;

    /// <summary>Why the last write failed (often antivirus software), or null.</summary>
    public string? LastError { get; private set; }

    private static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    /// <summary>Calls <paramref name="changed"/> as soon as someone edits the hosts file.</summary>
    public void Watch(Action changed)
    {
        try
        {
            watcher = new FileSystemWatcher(Path.GetDirectoryName(DefaultPath)!, "hosts")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            watcher.Changed += (_, _) => changed();
            watcher.Created += (_, _) => changed();
            watcher.Deleted += (_, _) => changed();
            watcher.Renamed += (_, _) => changed();
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception e)
        {
            Log.Warn("Can't watch the hosts file: " + e.Message);
        }
    }

    /// <summary>Writes the section for <paramref name="blockedDomains"/>; true if any file changed.</summary>
    public bool Apply(IReadOnlyList<string> blockedDomains)
    {
        var hostnames = HostsFile.HostnamesFor(blockedDomains);
        var changed = false;
        string? error = null;
        foreach (var path in Paths())
        {
            try
            {
                var existing = File.Exists(path) ? File.ReadAllText(path) : "";
                var merged = HostsFile.Merge(existing, hostnames, blockedDomains);
                if (merged == existing) continue;
                Write(path, merged);
                changed = true;
            }
            catch (Exception e)
            {
                error = $"{path}: {e.Message}";
                Log.Warn("Couldn't update the hosts file. " + error);
            }
        }
        LastError = error;
        if (changed)
        {
            Native.DnsFlushResolverCache();
            Log.Info($"Hosts file updated: {blockedDomains.Count} site(s) blocked.");
        }
        return changed;
    }

    public void Dispose() => watcher?.Dispose();

    /// <summary>
    /// The standard hosts file, and also the one Windows actually reads if its location was moved in the registry
    /// (Tcpip\Parameters\DataBasePath), so moving it doesn't escape the blocks.
    /// </summary>
    private static IEnumerable<string> Paths()
    {
        var standard = DefaultPath;
        yield return standard;
        var configured = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "DataBasePath", null) as string;
        if (string.IsNullOrWhiteSpace(configured)) yield break;
        var other = Path.Combine(Environment.ExpandEnvironmentVariables(configured), "hosts");
        if (!string.Equals(Path.GetFullPath(other), Path.GetFullPath(standard), StringComparison.OrdinalIgnoreCase))
        {
            yield return other;
        }
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        if (file.Exists && file.IsReadOnly) file.IsReadOnly = false;
        // The DNS client or antivirus software may have the file open for a moment.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(200);
            }
        }
    }
}
