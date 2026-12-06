# my minimalist for Windows

A website blocker for Windows that won't let you talk yourself out of your own rules. It's the Windows counterpart of the Android app in `../android`, without the home screen and without app blocking.

- **Rules** block websites (and all their subdomains), **YouTube Shorts** and **YouTube channels**, either **for good** (lifetime) or **on a daily schedule** (e.g. weekdays 09:00–17:00, or 22:00–07:00 overnight). Presets cover the usual suspects (Facebook, Instagram, Reddit, X, TikTok, YouTube, …) with their alternate domains.
- **Locks:** while a rule is running it can't be deleted or loosened. You can only add to it. A lifetime rule is always running.
- **A Windows service enforces the rules**, so blocks hold with the window closed, for every browser and every user account on the computer. While any rule exists, the service can't be stopped and the app can't be uninstalled.
- **Your rules and browsing stay on the computer.** The network traffic is a time check against your Windows time server (and `time.windows.com`), plus, while YouTube channels are blocked, asking YouTube which channel made a video you open (see below).

## Build and install

Requirements: Windows 10 or 11 (x64). Building needs the [.NET 10 SDK](https://dotnet.microsoft.com/download). Running needs the .NET 10 Desktop Runtime, which the SDK includes.

```powershell
dotnet test MyMinimalist.slnx
dotnet publish src/MyMinimalist -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false -o publish
publish\MyMinimalist.exe
```

The window offers **Install**, which asks for administrator rights once. `MyMinimalist.exe --install` does the same from a terminal. Installing:

- copies the program to `C:\Program Files\MyMinimalist`;
- registers the `MyMinimalist` service, which starts automatically;
- starts the tray icon at every sign-in;
- adds my minimalist to the Start menu and to *Settings → Apps*.

To make the program a standalone exe that doesn't need the runtime installed, use `--self-contained true` instead (about 150 MB).

**Updating:** build again and run `publish\MyMinimalist.exe --install`. Installing over a running copy is fine: the service restarts itself on the new version, and the tray icon switches over by itself. Rules are kept.

**Uninstalling:** *Settings → Apps → Installed apps → my minimalist*, or `MyMinimalist.exe --uninstall`. This only works once no rules exist. Delete them outside their hours first; lifetime rules mean my minimalist stays.

## How blocking works

Only documented Windows mechanisms are used: the hosts file, browser policy, UI Automation (the interface screen readers use) and a service. No drivers, no exploits.

| Layer | What it does |
|---|---|
| Hosts file | Blocked sites, their common subdomains (`www.`, `m.`, `mobile.`, `web.`, `app.`, …) and the presets' known hosts point to `0.0.0.0` / `::`. Every browser and app uses it. If the hosts file already lists one of those names elsewhere, that line is switched off while the site is blocked and restored afterwards. The DNS cache is flushed after each change. |
| Browser policy | Chrome, Edge, Brave and Chromium get the sites in `URLBlocklist`, and Firefox gets them in `WebsiteFilter`, along with `youtube.com/shorts` while Shorts are blocked. This blocks **every** subdomain, and works even when the browser does its own name lookups. These browsers will say they're "managed by your organization". Firefox applies changes when it restarts. Policies you or your organization set yourselves are left alone. |
| Tab guard | The hosts file and policies stop new visits, but a page that was open before a schedule started keeps working until it's reloaded. So while sites are blocked, the tray agent reads the **address bar** (never the page) of the browser in front. If it shows a blocked site, the tab goes back a page, or closes if there's nothing to go back to, and a "Not now." card appears. It also blocks YouTube Shorts and channels (below). It never acts while you're typing in the address bar or holding a modifier key. |
| Service | Runs as LocalSystem. Checks every 15 seconds and at the exact minute a schedule starts or ends, and puts back anything that was changed. |

### YouTube: Shorts and channels

Each rule has a **Block Shorts** switch and a list of YouTube channels next to its sites. The rest of YouTube keeps working.

**Shorts** (`youtube.com/shorts/…`) are blocked twice over. Chrome, Edge, Brave, Chromium and Firefox refuse to open a Shorts link through their block list. But YouTube moves between its own pages without loading a new one, which the browsers' lists don't see, so the tab guard also goes back from the Shorts player. If going back lands on another Short, the tab closes. The Shorts shelf on YouTube's home page stays visible; opening one is what's blocked. Typing `youtube.com/shorts` into the sites box turns on Block Shorts rather than blocking all of YouTube.

**Channels:** add a channel by its **@handle** (shown under its name on the channel page), or paste a link to the channel or to any of its videos. A plain name (`Rick Astley`) also works, but only for videos, since a channel page's address shows its handle, not its name. Names and handles are compared ignoring case, spaces and accents, so `@MrBeast` and `Mr Beast` are the same channel.

| What | How |
|---|---|
| A blocked channel's page (`youtube.com/@handle`, `/c/…`, `/user/…`, and its tabs) | Left like a blocked site: back a page, or the tab closes. |
| A video by a blocked channel (`/watch?v=…`, `/shorts/…`, `/live/…`, `youtu.be/…`) | The address only holds the video's id, so the tab guard asks YouTube who made it, through YouTube's public oEmbed endpoint (the one other sites use to embed videos). It sends the video id and nothing else: no cookies, no account. If a blocked channel made it, **the tab closes**: going back isn't enough, because YouTube keeps playing the video in its mini player. The answer arrives within a second or so, and is remembered while the tray agent runs. |

Channels are blocked by the tab guard alone. The hosts file and browser policies can't see who made a video.

Adding a single page in the sites box (`reddit.com/r/something`) is refused with an explanation, because a whole site is what gets blocked.

Rules live in `C:\ProgramData\MyMinimalist\rules.json`, which only the service can write, with a second copy in the registry (`HKLM\SOFTWARE\MyMinimalist`). Each copy repairs the other. The window talks to the service over a named pipe, and the service checks the locks on every change, so editing the files or sending requests directly can't loosen a rule.

### Closing the workarounds

Tamper protection is on **whenever any rule exists**. Rules can only be removed outside their hours, and lifetime rules never. So the only way to switch protection off is to wait until no rule is running and delete them all.

| Workaround | What stops it |
|---|---|
| Delete or edit the rule | A running rule is locked, and edits that loosen it are refused: removing a site or channel, or switching off Block Shorts. Lifetime rules are permanent. Respelling a channel (`@MrBeast` → `Mr Beast`) counts as keeping it. |
| Stop or disable the service (Services, `sc`, Task Manager) | The service's permissions let administrators start it, not stop or reconfigure it: Windows answers "Access denied". |
| End its process | Windows restarts it after 2 seconds, every time. The hosts file and policies stay in place while it's down anyway. |
| Change its startup type or program path in the registry | Set back within a minute. |
| Uninstall | Refused while rules exist. The service won't let go of its own protection. |
| Edit the hosts file | Rewritten as soon as it's saved. Your own lines are kept, but any that would unblock a blocked site are switched off. |
| Point Windows at another hosts file (`DataBasePath`) | That file gets the blocks too. |
| Delete the browser policies | Written back at the next check. |
| Change the clock | Caught by comparing the clock with the system's uptime, and across restarts. **Every schedule is enforced all day** until the clock matches network time again. Going offline doesn't help: a changed clock stays flagged until it can be checked. |
| Change the time zone | Schedules follow the time zone they were set in, unless *Set time zone automatically* is on. |
| Quit the tray icon | *Quit* is disabled while rules exist. If the tray agent is killed, the service starts it again within seconds. Blocking doesn't depend on it anyway, only the tab guard does. |
| Safe mode | The service is registered to run in safe mode, with or without networking. |
| Private / incognito windows | The hosts file and policies apply there too, and the tab guard reads their address bars. |
| Another browser | The hosts file applies to every browser. The tab guard knows Chrome, Edge, Brave, Chromium, Firefox, Opera, Vivaldi, LibreWolf, Waterfox, Floorp, Thorium and Zen. |
| Different domain / mobile site | Subdomains are covered (see below), and presets include alternate domains (`fb.com`, `redd.it`, `youtu.be`, `t.co`, …). |

### What can't be closed (honestly)

- **An administrator account can always undo the blocks with enough effort:** taking ownership of the service, editing the registry from Windows Recovery or another operating system, or reinstalling Windows. The window recommends the fix: use a **standard account** day to day, and keep the administrator password somewhere inconvenient. A standard account can't touch the hosts file, the policies or the service at all.
- **Anything that looks up names somewhere else:** a web proxy, Tor, or a browser's built-in VPN. In Chrome, Edge, Brave, Chromium and Firefox the browser policy still blocks the site. In other browsers only the tab guard remains.
- **Subdomains in browsers without policy support.** A hosts file can't hold wildcards, so it lists each site with its common subdomains. An unusual subdomain still opens in, say, Opera, until the tab guard sees it.
- **Windows that aren't in front.** The tab guard only looks at the browser in front. A blocked page left open in a background window (e.g. playing audio) keeps going until you switch to it.
- **YouTube outside a browser tab:** videos embedded in other sites (the address bar shows the other site), YouTube installed as an app from Chrome or Edge (its window has no address bar), and other YouTube front ends (Invidious, Piped, FreeTube). Add `youtube.com` itself, or those front ends' sites, to a rule if they matter.
- **A Short opened as an ordinary video** (`youtube.com/watch?v=` with a Short's id) plays in the normal player: its address doesn't say it's a Short. Its channel's block still applies.
- **When YouTube can't be asked** (offline, or YouTube's oEmbed endpoint is down or refuses), a video plays. Private and removed videos can't be looked up either.
- **A channel added by name only** isn't recognised on its own channel page, unless the @handle happens to match the name. And `youtube.com/channel/UC…` addresses can't be matched to a channel; YouTube's own links use @handles.
- **Browsers running as administrator** can't be read by the tab guard, which runs with your normal rights.
- **Sites reached by IP address** rather than by name bypass the hosts file.
- **Browser updates can move the address bar.** The tab guard finds it by its id (`OmniboxViewViews` in Chromium browsers, `urlbar-input` in Firefox) and otherwise falls back to the first text field. If a browser stops being recognised, see `FindAddressBar` in `src/MyMinimalist/Ui/TabGuard.cs`.
- **Work and school computers:** if your organization manages browser policies, its next policy refresh may replace these block lists.
- **Microsoft Defender** may report a blocked Microsoft-owned site in the hosts file as `SettingsModifier:Win32/HostsFileHijack`. Allow it in *Windows Security → Protection history*. Until you do, the browser policies still block it.

## Project layout

```
MyMinimalist.slnx
src/MyMinimalist.Core/       pure C#: Rule, Schedule, Policy (locks, fail-closed clock), Domains, Presets,
                             YouTube (Shorts, channels), HostsFile, BrowserPolicies, RuleJson, JumpDetector. Unit-tested.
src/MyMinimalist/            the program (one exe, several roles; see Program.cs)
  Blocking/                  the service: Guard (enforcement loop, pipe requests), RuleStore, HostsWriter,
                             PolicyWriter, ClockMonitor, Sntp, Hardening, AgentLauncher, PipeServer
  Ipc/                       the window's side of the named pipe
  Setup/                     install, update, uninstall
  Ui/                        tray agent, window, rule editor, tab guard (+ VideoOwners: who made a video),
                             "Not now." card
tests/MyMinimalist.Core.Tests/
```

Logs: the service writes to `C:\ProgramData\MyMinimalist\service.log`; the window and tray agent write to `%LocalAppData%\MyMinimalist`.
