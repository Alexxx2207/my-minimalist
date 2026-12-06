using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyMinimalist.Core;
using MyMinimalist.Ipc;
using MyMinimalist.Setup;

namespace MyMinimalist.Ui;

/// <summary>The window: rules, how they're enforced, and (before installing) the install button.</summary>
internal sealed class MainForm : Form
{
    private readonly Agent agent;
    private readonly FlowLayoutPanel content;
    private string rendered = "";
    private bool busy;
    private bool dialogOpen;
    private FormWindowState lastWindowState;

    public MainForm(Agent agent)
    {
        this.agent = agent;
        Text = AppInfo.DisplayName;
        Icon = AppIcon.Get();
        BackColor = Theme.Paper;
        ForeColor = Theme.Ink;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(LogicalToDeviceUnits(560), LogicalToDeviceUnits(740));
        MinimumSize = new Size(LogicalToDeviceUnits(440), LogicalToDeviceUnits(420));

        content = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(LogicalToDeviceUnits(28), LogicalToDeviceUnits(18), LogicalToDeviceUnits(28), LogicalToDeviceUnits(28)),
        };
        Controls.Add(content);

        lastWindowState = WindowState;
        ResizeEnd += (_, _) => Render(force: true);
        Resize += (_, _) =>
        {
            if (WindowState == lastWindowState) return;
            lastWindowState = WindowState;
            if (WindowState != FormWindowState.Minimized) Render(force: true);
        };
        Shown += (_, _) => Render(force: true);
        Render(force: true);
    }

    private int ContentWidth =>
        Math.Max(LogicalToDeviceUnits(200), content.ClientSize.Width - content.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);

    /// <summary>Redraws if anything shown has changed (or always, with <paramref name="force"/>).</summary>
    public void Render(bool force = false)
    {
        if (dialogOpen || IsDisposed) return;
        var status = agent.Status;
        var state = agent.State;
        var policy = state?.Policy();
        var key = ViewKey(status, state, policy);
        if (!force && key == rendered) return;
        rendered = key;

        var scroll = -content.AutoScrollPosition.Y;
        content.SuspendLayout();
        foreach (var control in content.Controls.Cast<Control>().ToList()) control.Dispose();
        var width = ContentWidth;
        content.Controls.Add(Theme.Text("focus", width, Theme.Heading, margin: new Padding(0, 0, 0, 4)));
        if (status == ServiceStatus.Running && state is not null && policy is not null)
        {
            RenderRunning(width, state, policy);
        }
        else if (status == ServiceStatus.NotInstalled)
        {
            RenderNotInstalled(width);
        }
        else if (status == ServiceStatus.NotResponding)
        {
            RenderNotResponding(width);
        }
        else
        {
            content.Controls.Add(Theme.DimText("Connecting…", width));
        }
        content.ResumeLayout();
        content.AutoScrollPosition = new Point(0, scroll);
    }

    private static string ViewKey(ServiceStatus status, ServiceState? state, Policy? policy)
    {
        var parts = new List<string> { status.ToString() };
        if (state is not null && policy is not null)
        {
            parts.Add($"{state.ClockTrusted} {state.ZoneDiffers} {state.ZoneName} {state.HostsError}");
            foreach (var rule in state.Rules)
            {
                parts.Add(RuleJson.ToJson(rule).ToJsonString());
                parts.Add(BlockMessages.RuleState(rule, policy));
            }
        }
        return string.Join("\n", parts);
    }

    private void RenderRunning(int width, ServiceState state, Policy policy)
    {
        content.Controls.Add(Theme.DimText(BlockedNow(policy), width));
        if (!state.ClockTrusted)
        {
            content.Controls.Add(Theme.Text(
                "The clock was changed by hand, so every schedule is on all day until the clock matches network time " +
                "again. To fix it: Settings → Time & language → Date & time → Sync now.",
                width, Theme.Small, Theme.Danger));
        }

        content.Controls.Add(Theme.Section("Rules", width));
        if (state.Rules.Count == 0)
        {
            content.Controls.Add(Theme.DimText("No rules yet. A rule blocks websites, YouTube Shorts or YouTube channels on a daily schedule or for good.", width));
        }
        foreach (var rule in state.Rules)
        {
            var id = rule.Id;
            content.Controls.Add(new RuleRow(
                rule.Name,
                BlockMessages.RuleState(rule, policy),
                BlockMessages.RuleTiming(rule),
                BlockMessages.RuleSites(rule),
                policy.IsLocked(rule),
                width,
                () => Edit(id)));
        }
        content.Controls.Add(Theme.Button("New rule", () => Edit(null)));

        content.Controls.Add(Theme.Section("How blocking works here", width));
        Check(width, state.HostsError is null, "Blocking service", state.HostsError is null
            ? "Running. Blocked sites go into the hosts file, which every browser and app on this computer uses."
            : $"It couldn't write the hosts file ({state.HostsError}). Security software sometimes prevents this: allow my minimalist in it.");
        var browsers = InstalledBrowsers.Find();
        Check(width, browsers.Count > 0, "Browsers", browsers.Count > 0
            ? $"{JoinNames(browsers)} also block every subdomain, through browser policy. That's why they say they're " +
              "“managed by your organization”. Firefox applies changes when it restarts."
            : "Chrome, Edge, Brave or Firefox would also block every subdomain. Other browsers rely on the hosts file, " +
              "which lists each site with its common subdomains (www., m., …).");
        Check(width, true, "Tab guard",
            "When a browser in front shows a blocked site, it goes back a page, or closes the tab if there's nothing to go back to.");
        if (state.Rules.Any(r => r.BlockShorts))
        {
            Check(width, true, "YouTube Shorts",
                "Chrome, Edge, Brave and Firefox refuse to open Shorts links. The tab guard leaves Shorts reached from " +
                "inside YouTube, and Shorts in other browsers.");
        }
        if (state.Rules.Any(r => r.Channels.Count > 0))
        {
            Check(width, true, "YouTube channels",
                "The tab guard also leaves a blocked channel's page and closes the tab of any video it made. A video's " +
                "address doesn't say who made it, so the tab guard asks YouTube, sending only the video's id.");
        }
        Check(width, state.ClockTrusted, "Clock", state.ClockTrusted
            ? "Matches network time."
            : "Changed by hand. Every schedule stays on until it matches network time again.");
        if (state.ZoneDiffers)
        {
            content.Controls.Add(Indented(width,
                $"Schedules follow {state.ZoneName}, the time zone they were set in, so changing the time zone can't " +
                "move them. Turn on “Set time zone automatically” to have them follow the computer."));
        }

        content.Controls.Add(Theme.Section("Maximum protection (optional)", width));
        var administrator = Native.IsAdministratorAccount();
        Check(width, !administrator, "Everyday account", administrator
            ? "You're signed in as an administrator. With enough effort, an administrator can always undo blocks " +
              "(safe mode tricks, editing the registry, another operating system). A standard account for daily use " +
              "closes that door: Settings → Accounts → Other users. Keep the administrator password somewhere inconvenient."
            : "You're using a standard account. It can't edit the hosts file, browser policies or this service.");

        content.Controls.Add(Theme.Section("About", width));
        content.Controls.Add(Theme.DimText(
            (state.Rules.Count == 0
                ? "To uninstall: Settings → Apps → Installed apps → my minimalist. "
                : "While rules exist, my minimalist can't be stopped or uninstalled. ") +
            "Your rules and browsing stay on this computer. Its network traffic is a time check against your Windows " +
            "time server and, while YouTube channels are blocked, asking YouTube who made a video you open. " +
            $"Version {AppInfo.Version}.", width));
    }

    private static string BlockedNow(Policy policy)
    {
        int sites = policy.BlockedDomains.Count, channels = policy.BlockedChannels.Count;
        var parts = new List<string>();
        if (sites > 0) parts.Add(sites == 1 ? "1 site" : $"{sites} sites");
        if (policy.BlocksShorts) parts.Add("YouTube Shorts");
        if (channels > 0) parts.Add(channels == 1 ? "1 YouTube channel" : $"{channels} YouTube channels");
        if (parts.Count == 0) return "Nothing is blocked right now.";
        var list = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        var single = parts.Count == 1 && sites + channels == 1;
        return $"{list} {(single ? "is" : "are")} blocked right now.";
    }

    private void RenderNotInstalled(int width)
    {
        content.Controls.Add(Theme.Text("Block websites, YouTube Shorts and YouTube channels on a schedule, or for good.", width));
        content.Controls.Add(Theme.DimText(
            "my minimalist isn't installed yet. It runs as a Windows service, so blocks hold when this window is " +
            "closed and can't be switched off while rules exist. Installing asks for administrator rights once.", width));
        var install = Theme.Button(busy ? "Installing…" : "Install", Install, primary: true);
        install.Enabled = !busy;
        content.Controls.Add(install);
    }

    private void RenderNotResponding(int width)
    {
        content.Controls.Add(Theme.Text("The blocking service isn't responding.", width));
        content.Controls.Add(Theme.DimText(
            "Your blocks stay in place in the meantime. Starting it usually fixes this. If not, restart the computer.", width));
        var start = Theme.Button(busy ? "Starting…" : "Start it", StartService, primary: true);
        start.Enabled = !busy;
        content.Controls.Add(start);
    }

    private void Check(int width, bool done, string title, string detail)
    {
        content.Controls.Add(Theme.Text($"{(done ? "✓" : "○")}  {title}", width, Theme.Bold, done ? Theme.Ink : Theme.Dim, new Padding(0, 8, 0, 0)));
        content.Controls.Add(Indented(width, detail));
    }

    private Label Indented(int width, string text)
    {
        var indent = LogicalToDeviceUnits(22);
        return Theme.DimText(text, width - indent, new Padding(indent, 0, 0, 4));
    }

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    private void Edit(string? id)
    {
        var state = agent.State;
        if (state is null) return;
        var rule = id is null ? null : state.Rules.FirstOrDefault(r => r.Id == id);
        if (id is not null && rule is null) return; // gone since the list was drawn

        dialogOpen = true;
        try
        {
            using var editor = new RuleEditorForm(state, rule);
            editor.ShowDialog(this);
        }
        finally
        {
            dialogOpen = false;
        }
        agent.Refresh();
        // Redraw after this click has been handled: the row that was clicked is about to be replaced.
        BeginInvoke(new Action(() => Render(force: true)));
    }

    private async void Install()
    {
        if (busy) return;
        busy = true;
        Render(force: true);
        try
        {
            var exitCode = await Task.Run(() => Installer.RunElevated("--install --quiet"));
            if (exitCode is not (0 or 1223))
            {
                MessageBox.Show(this,
                    "Installing didn't finish. Details are in " + Path.Combine(AppInfo.UserDir, "install.log") + ".",
                    AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception e)
        {
            Log.Error("Install", e);
        }
        finally
        {
            busy = false;
        }
        agent.Refresh();
        Render(force: true);
    }

    private async void StartService()
    {
        if (busy) return;
        busy = true;
        Render(force: true);
        try
        {
            await ServiceControl.TryStartAsync();
        }
        finally
        {
            busy = false;
        }
        agent.Refresh();
        Render(force: true);
    }
}
