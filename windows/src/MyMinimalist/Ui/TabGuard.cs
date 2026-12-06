using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using MyMinimalist.Core;
using MyMinimalist.Ipc;

namespace MyMinimalist.Ui;

/// <summary>
/// Catches a blocked site that is already open. The hosts file and browser policies stop new visits, but a page
/// loaded before a schedule started keeps working until it's reloaded. So while sites are blocked, this looks at the
/// address bar of the browser in front (never the page itself), and if it shows a blocked site it goes back a page,
/// or closes the tab if there's nothing to go back to, and shows "Not now.".
/// <para>
/// It also leaves YouTube Shorts when they're blocked: browser policy only stops Shorts pages that are loaded, and
/// moving to Shorts from inside YouTube loads none.
/// And it is the only thing that blocks YouTube channels. Their pages (youtube.com/@handle) are left like a blocked
/// site. A video's address doesn't say who made it, so for those it asks YouTube (see <see cref="VideoOwners"/>)
/// and closes the tab if a blocked channel made it.
/// </para>
/// </summary>
/// <remarks>
/// Uses UI Automation, the interface screen readers use. Runs in the signed-in user's session, inside the tray agent.
/// </remarks>
internal sealed class TabGuard
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "brave", "firefox", "chromium", "opera", "vivaldi", "librewolf", "waterfox", "floorp", "thorium", "zen",
    };

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan AfterAction = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan BackThenClose = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan RetryFind = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PruneEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan AskingYouTube = TimeSpan.FromMilliseconds(250);

    private readonly Func<ServiceState?> state;
    private readonly Action<BlockMessage> notify;
    private readonly VideoOwners owners = VideoOwners.Shared;
    private readonly Dictionary<IntPtr, AutomationElement> addressBars = new();
    private readonly Dictionary<IntPtr, DateTime> notFound = new();
    private readonly Dictionary<uint, string> processNames = new();
    private DateTime prunedAt = DateTime.UtcNow;
    private (IntPtr Window, DateTime At)? wentBack;

    public TabGuard(Func<ServiceState?> state, Action<BlockMessage> notify)
    {
        this.state = state;
        this.notify = notify;
    }

    public void Start()
    {
        var thread = new Thread(Loop) { IsBackground = true, Name = "tab guard" };
        thread.SetApartmentState(ApartmentState.MTA); // UI Automation clients belong off the UI thread
        thread.Start();
    }

    private void Loop()
    {
        while (true)
        {
            var pause = Poll;
            try
            {
                pause = Check();
            }
            catch (Exception e)
            {
                Log.Warn("Tab guard: " + e.Message);
            }
            Thread.Sleep(pause);
        }
    }

    private TimeSpan Check()
    {
        var policy = state()?.Policy();
        if (policy is null || !policy.HasActiveWebRules)
        {
            addressBars.Clear();
            notFound.Clear();
            wentBack = null;
            return Poll;
        }
        Prune();

        var window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero || !IsBrowser(window)) return Poll;
        var bar = AddressBar(window);
        if (bar is null) return Poll;

        string? shown;
        try
        {
            if (bar.Current.HasKeyboardFocus) return Poll; // still typing: wait for Enter
            shown = bar.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern value ? value.Current.Value : null;
        }
        catch (Exception)
        {
            addressBars.Remove(window); // the window changed under us: find the bar again next time
            return Poll;
        }

        if (Domains.Parse(shown) is not { } address)
        {
            if (wentBack?.Window == window) wentBack = null;
            return Poll;
        }

        if (policy.RuleBlockingHost(address.Host) is { } siteRule)
        {
            return Act(window, Leave.GoBack, BlockMessages.Site(address.Host, siteRule, policy), address.Host);
        }

        if (policy.RuleBlockingShorts is { } shortsRule && YouTube.IsShorts(address))
        {
            // Back leaves the Shorts player, or lands on the previous Short and then closes the tab.
            return Act(window, Leave.GoBack, BlockMessages.Shorts(shortsRule, policy), "YouTube Shorts");
        }

        if (policy.HasActiveChannelRules)
        {
            if (YouTube.OnPage(address) is { } page && policy.RuleBlockingChannel(page) is { } pageRule)
            {
                var channel = pageRule.Channels.FirstOrDefault(c => YouTube.Same(c, page)) ?? page;
                return Act(window, Leave.GoBack, BlockMessages.Channel(channel, pageRule, policy), $"the channel page of {channel}");
            }
            if (YouTube.VideoId(shown) is { } videoId)
            {
                if (!owners.TryFind(videoId, out var owner)) return AskingYouTube;
                if (owner is not null && policy.RuleBlockingChannel(owner.Name, owner.Handle) is { } videoRule)
                {
                    // Going back isn't enough for a video: YouTube keeps playing it in its mini player.
                    return Act(window, Leave.CloseTab, BlockMessages.Channel(owner.Name, videoRule, policy), $"a video by {owner.Name}");
                }
            }
        }

        if (wentBack?.Window == window) wentBack = null;
        return Poll;
    }

    private enum Leave
    {
        /// <summary>Go back a page, or close the tab if that didn't leave.</summary>
        GoBack,

        /// <summary>Close the tab straight away.</summary>
        CloseTab,
    }

    /// <summary>Leaves a blocked page. <paramref name="what"/> is for the log.</summary>
    private TimeSpan Act(IntPtr window, Leave leave, BlockMessage message, string what)
    {
        // Keys sent now would combine with any the user is holding: Ctrl+Shift+W would close the whole window.
        if (Native.AnyModifierDown() || Native.GetForegroundWindow() != window) return Poll;

        var backFailed = wentBack is { } back && back.Window == window && DateTime.UtcNow - back.At < BackThenClose;
        if (leave == Leave.CloseTab || backFailed)
        {
            // Closing also covers going back not leaving the site, e.g. when it was the tab's first page.
            Native.SendChord(Native.VK_CONTROL, Native.VK_W);
            wentBack = null;
            if (!backFailed) notify(message); // after going back, the message is already showing
            Log.Info($"Closed a tab showing {what}.");
        }
        else
        {
            Native.SendChord(Native.VK_MENU, Native.VK_LEFT); // Alt+Left: back
            wentBack = (window, DateTime.UtcNow);
            notify(message);
            Log.Info($"Went back from {what}.");
        }
        return AfterAction;
    }

    private bool IsBrowser(IntPtr window)
    {
        Native.GetWindowThreadProcessId(window, out var processId);
        if (processId == 0) return false;
        if (!processNames.TryGetValue(processId, out var name))
        {
            try
            {
                using var process = Process.GetProcessById((int)processId);
                name = process.ProcessName;
            }
            catch (Exception)
            {
                name = "";
            }
            processNames[processId] = name;
        }
        return Browsers.Contains(name);
    }

    private AutomationElement? AddressBar(IntPtr window)
    {
        if (addressBars.TryGetValue(window, out var known)) return known;
        if (notFound.TryGetValue(window, out var failedAt) && DateTime.UtcNow - failedAt < RetryFind) return null;

        AutomationElement? found = null;
        try
        {
            found = FindAddressBar(AutomationElement.FromHandle(window));
        }
        catch (Exception)
        {
            // window closed, or the browser runs as administrator
        }
        if (found is null)
        {
            notFound[window] = DateTime.UtcNow;
            return null;
        }
        notFound.Remove(window);
        addressBars[window] = found;
        return found;
    }

    /// <summary>
    /// Chromium browsers name their address bar's class "OmniboxViewViews"; Firefox gives it the id "urlbar-input".
    /// Otherwise the first text field in the browser's own toolbars is it. Page content is never searched.
    /// </summary>
    private static AutomationElement? FindAddressBar(AutomationElement root)
    {
        var walker = TreeWalker.ControlViewWalker;
        var budget = 1500;
        AutomationElement? firstEdit = null;

        AutomationElement? Visit(AutomationElement element, int depth)
        {
            if (--budget < 0 || depth > 30) return null;
            var info = element.Current;
            if (info.ControlType == ControlType.Document) return null; // a web page: not the address bar, and possibly huge
            if (info.ControlType == ControlType.Edit)
            {
                if (info.ClassName == "OmniboxViewViews" || info.AutomationId == "urlbar-input") return element;
                firstEdit ??= element;
            }
            for (var child = walker.GetFirstChild(element); child is not null && budget >= 0; child = walker.GetNextSibling(child))
            {
                var match = Visit(child, depth + 1);
                if (match is not null) return match;
            }
            return null;
        }

        var exact = Visit(root, 0);
        if (exact is not null) return exact;
        return firstEdit is not null && firstEdit.TryGetCurrentPattern(ValuePattern.Pattern, out _) ? firstEdit : null;
    }

    private void Prune()
    {
        if (DateTime.UtcNow - prunedAt < PruneEvery) return;
        prunedAt = DateTime.UtcNow;
        processNames.Clear(); // process ids get reused
        notFound.Clear();
        foreach (var window in addressBars.Keys.Where(w => !Native.IsWindow(w)).ToList()) addressBars.Remove(window);
    }
}
