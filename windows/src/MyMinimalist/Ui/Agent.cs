using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyMinimalist.Ipc;
using MyMinimalist.Setup;

namespace MyMinimalist.Ui;

internal enum ServiceStatus { Unknown, Running, NotResponding, NotInstalled }

/// <summary>
/// The tray agent: one per signed-in user. Keeps an icon in the notification area, runs the <see cref="TabGuard"/>,
/// asks the service for its state every few seconds, starts the service if it was stopped, and owns the window.
/// It can't be quit from its menu while rules exist; if it's ended another way, the service starts it again.
/// </summary>
internal sealed class Agent : ApplicationContext
{
    public const string ShowEventName = @"Local\MyMinimalist.Show";
    private const string MutexName = @"Local\MyMinimalist.Agent";

    private readonly Control invoker = new();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem quitItem;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };
    private readonly TabGuard tabGuard;
    private MainForm? window;
    private volatile ServiceState? state;
    private bool refreshing;
    private bool handedOff;
    private bool exiting;
    private DateTime lastStartAttempt = DateTime.MinValue;

    private Agent(bool showWindow, EventWaitHandle showEvent)
    {
        _ = invoker.Handle; // so background threads can post to this (UI) thread

        quitItem = new ToolStripMenuItem("Quit", null, (_, _) => Quit());
        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("Open my minimalist", null, (_, _) => ShowWindow());
        open.Font = new Font(menu.Font, FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(quitItem);

        tray = new NotifyIcon { Icon = AppIcon.Get(), Text = AppInfo.DisplayName, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowWindow();
        };

        tabGuard = new TabGuard(() => state, message => Post(() => NotNowForm.Present(message)));
        tabGuard.Start();

        timer.Tick += (_, _) => Refresh();
        timer.Start();

        var listener = new Thread(() =>
        {
            try
            {
                while (showEvent.WaitOne()) Post(ShowWindow);
            }
            catch (Exception)
            {
                // the event is disposed when the agent exits
            }
        }) { IsBackground = true, Name = "show window" };
        listener.Start();

        Refresh();
        if (showWindow) ShowWindow();
    }

    public ServiceState? State => state;

    public ServiceStatus Status { get; private set; } = ServiceStatus.Unknown;

    /// <summary>
    /// Runs the agent, or if one is already running for this user, asks it to show its window and returns.
    /// <paramref name="handoff"/>: an older version is handing over and will exit shortly, so wait for it.
    /// </summary>
    public static int Run(bool trayOnly, bool handoff)
    {
        Log.Init(Path.Combine(AppInfo.UserDir, "agent.log"));
        using var mutex = new Mutex(false, MutexName);
        bool owned;
        try
        {
            owned = mutex.WaitOne(handoff ? TimeSpan.FromSeconds(15) : TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            owned = true; // the previous agent ended without letting go
        }

        if (!owned)
        {
            if (!trayOnly)
            {
                try
                {
                    using var show = EventWaitHandle.OpenExisting(ShowEventName);
                    show.Set();
                }
                catch (Exception)
                {
                    // the other agent is just starting or just ending
                }
            }
            return 0;
        }

        try
        {
            using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            using var agent = new Agent(!trayOnly, showEvent);
            Application.Run(agent);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
        return 0;
    }

    /// <summary>Asks the service for its state now (in the background) and updates the icon and window.</summary>
    public void Refresh()
    {
        if (refreshing) return;
        refreshing = true;
        Task.Run(() =>
        {
            var latest = ServiceClient.State();
            var status = latest is not null ? ServiceStatus.Running
                : ServiceControl.Exists() ? ServiceStatus.NotResponding
                : ServiceStatus.NotInstalled;
            Post(() =>
            {
                refreshing = false;
                Apply(latest, status);
            });
        });
    }

    public void ShowWindow()
    {
        if (window is null || window.IsDisposed)
        {
            window = new MainForm(this);
            window.FormClosed += (_, _) =>
            {
                window = null;
                // Before installing there's nothing for the tray agent to do.
                if (Status == ServiceStatus.NotInstalled) ExitThread();
            };
            window.Show();
        }
        else
        {
            if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            window.Activate();
        }
    }

    protected override void ExitThreadCore()
    {
        // Closing the window below can come back here (see ShowWindow); the first call finishes the job.
        if (exiting) return;
        exiting = true;
        timer.Stop();
        tray.Visible = false;
        window?.Close();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tray.Dispose();
            invoker.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Apply(ServiceState? latest, ServiceStatus status)
    {
        state = latest;
        Status = status;
        if (status == ServiceStatus.NotResponding) StartServiceSometimes();
        if (latest is not null && HandOffToNewVersion(latest)) return;

        var rules = latest?.Rules.Count ?? 0;
        quitItem.Enabled = rules == 0;
        quitItem.Text = rules == 0 ? "Quit" : "Quit (not while rules exist)";
        tray.Text = TrayText(latest, status);
        window?.Render();
    }

    private static string TrayText(ServiceState? latest, ServiceStatus status)
    {
        if (status == ServiceStatus.NotInstalled) return "my minimalist · not installed";
        if (latest is null) return "my minimalist · service not responding";
        var blocked = latest.Policy().BlockedDomains.Count;
        return blocked switch
        {
            0 => "my minimalist · nothing blocked right now",
            1 => "my minimalist · 1 site blocked",
            _ => $"my minimalist · {blocked} sites blocked",
        };
    }

    /// <summary>Signed-in users may start the service (never stop it). Tries every half minute while it's down.</summary>
    private void StartServiceSometimes()
    {
        if (DateTime.UtcNow - lastStartAttempt < TimeSpan.FromSeconds(30)) return;
        lastStartAttempt = DateTime.UtcNow;
        Log.Warn("The service isn't responding; starting it.");
        _ = ServiceControl.TryStartAsync();
    }

    /// <summary>After an update, the service runs the new version while this agent still runs the old one: swap.</summary>
    private bool HandOffToNewVersion(ServiceState latest)
    {
        if (handedOff || latest.Version == AppInfo.Version || !File.Exists(AppInfo.InstalledExe)) return false;
        var installed = FileVersionInfo.GetVersionInfo(AppInfo.InstalledExe).FileVersion;
        if (installed is null || !Version.TryParse(installed, out var version) || version.ToString(3) != latest.Version) return false;
        handedOff = true;
        try
        {
            var arguments = window is null ? "--handoff --tray" : "--handoff";
            Process.Start(new ProcessStartInfo(AppInfo.InstalledExe, arguments) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception e)
        {
            Log.Warn("Couldn't start the new version: " + e.Message);
            return false;
        }
        Log.Info($"Handing over to version {latest.Version}.");
        ExitThread();
        return true;
    }

    private void Quit()
    {
        if ((state?.Rules.Count ?? 0) > 0) return;
        ExitThread();
    }

    private void Post(Action action)
    {
        try
        {
            if (!invoker.IsDisposed) invoker.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // exiting
        }
    }
}
