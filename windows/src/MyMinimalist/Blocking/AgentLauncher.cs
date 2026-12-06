using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace MyMinimalist.Blocking;

/// <summary>
/// While rules exist, makes sure the tray agent (and with it the tab guard) runs for everyone who is signed in.
/// Quitting it from Task Manager just means it comes back a few seconds later.
/// </summary>
internal sealed class AgentLauncher
{
    private static readonly TimeSpan Backoff = TimeSpan.FromSeconds(30);
    private readonly Dictionary<int, DateTime> lastStart = new();

    public void Ensure()
    {
        if (!File.Exists(AppInfo.InstalledExe)) return;
        var running = SessionsWithAgent();
        foreach (var session in Native.ActiveSessions())
        {
            if (running.Contains(session)) continue;
            if (lastStart.TryGetValue(session, out var last) && DateTime.UtcNow - last < Backoff) continue;
            lastStart[session] = DateTime.UtcNow;
            try
            {
                Native.StartInSession(session, AppInfo.InstalledExe, "--tray");
                Log.Info($"Started the tray agent in session {session}.");
            }
            catch (Exception e)
            {
                // E.g. nobody signed in yet at the lock screen.
                Log.Warn($"Couldn't start the tray agent in session {session}: {e.Message}");
            }
        }
    }

    private static HashSet<int> SessionsWithAgent()
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppInfo.InstalledExe));
        try
        {
            return processes.Select(SessionOf).Where(id => id > 0).ToHashSet();
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static int SessionOf(Process process)
    {
        try
        {
            return process.SessionId;
        }
        catch (Exception)
        {
            return -1;
        }
    }
}
