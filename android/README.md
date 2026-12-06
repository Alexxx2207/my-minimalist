# my minimalist

An Android home screen that helps you stop reaching for your phone, with a blocker that won't let you talk yourself out of your own rules.

- **Rules** block websites (and all their subdomains) and apps, either **for good** (lifetime) or **on a daily schedule** (e.g. weekdays 09:00–17:00, or 22:00–07:00 overnight).
- **Locks:** while a rule is running it can't be deleted, paused or loosened. You can only add more to it. A lifetime rule is always running.
- **Home screen:** text only, black and white. It shows a clock, up to 7 apps, how many times you've unlocked the phone today, and when your current focus period ends. Blocked apps vanish from the app list, and any app can be given a "breathe first" pause before it opens.
- **No internet permission.** Nothing the app sees leaves the phone.

## Build and install

Requirements: JDK 17 and the Android SDK (platform 35). Android Studio provides both.

```bash
./gradlew assembleDebug testDebugUnitTest
adb install -r app/build/outputs/apk/debug/app-debug.apk
```

> **Keep your signing key.** While rules exist, the app can't be uninstalled, and Android's installer screen for it is blocked.
> The only way to ship a fix is `adb install -r` with an APK **signed by the same key**. Debug builds use
> `~/.android/debug.keystore`. Back it up, or set up a release keystore before you create a lifetime rule.

## Setup (do this before adding rules)

Open the app → **focus** → *Setup*, and work down the checklist:

1. **Guard (accessibility):** Settings → Accessibility → my minimalist → On.
   Android 13+ greys this switch out for apps not installed from a store. If that happens, go to *App info → ⋮ → Allow restricted settings*, then try again.
2. **Uninstall protection (device admin).**
3. **Home screen:** make it the default home app.
4. **Battery:** allow it to run unrestricted.
5. **Automatic date & time** (and time zone) **on**.

Optional, from a computer with USB debugging (see *Maximum protection* below):

```bash
# Self-heal: if the guard is ever switched off, it switches straight back on (also enables grayscale)
adb shell pm grant dev.myminimalist android.permission.WRITE_SECURE_SETTINGS

# Device owner: blocks safe mode, guest users, clock changes; hides blocked apps entirely.
# Android only allows this with no accounts on the phone: remove them first, re-add afterwards.
adb shell dpm set-device-owner dev.myminimalist/.guard.AdminReceiver
```

## How blocking works

Only public Android APIs are used: an accessibility service, device admin, and optionally device owner. No exploits and no root.

| What | How |
|---|---|
| Blocked app opened (launcher, notification, recents, split screen) | Sent home immediately, then a "Not now." screen. With device owner, the app is hidden while blocked. |
| Blocked site in a supported browser | The guard reads the address bar, never the page. If you navigated there, it goes *back*. If the browser opened on a restored tab, it switches to a neutral page. Then the "Not now." screen. |
| Supported browsers | Chrome (+Beta/Dev/Canary), Firefox (+Beta/Nightly/Focus), Samsung Internet, Edge, Opera / Mini / GX, Brave, DuckDuckGo, Vivaldi, Kiwi, Ecosia, Yandex, Mi Browser, UC, Tor |
| Any other browser | Paused (sent home) while website rules are active, because it can't be checked |
| Installed web apps (PWAs) | Paused while website rules are active, because they hide their address |
| Subdomains, short links | `facebook.com` covers `m.facebook.com`, `web.facebook.com`…; presets include `fb.com`, `fb.me`, `instagr.am`, `lnkd.in`, `t.co`… |

### YouTube: Shorts and channels

Settings → **YouTube** holds two lifetime blocks that only grow: Shorts can be blocked but never unblocked, and channels can be added but never removed. The rest of YouTube keeps working. Add a channel by its name as its channel page shows it (e.g. `Rick Astley`): the YouTube app labels a channel by name, not by @handle. Add the @handle too to block its channel page in browsers.

| What | How |
|---|---|
| Shorts in the YouTube app | The full-screen Shorts player (`reel_recycler`, `reel_watch_player`…) is detected; the Shorts shelf in feeds is left alone. The Short is paused, YouTube steps back out of it, and you're sent home. |
| A blocked channel in the YouTube app | The channel's own subscribe button, avatar and page header name it ("Subscribe to Rick Astley.", "Rick Astley, Official Artist Channel 4.56M subscribers"). Seeing one of those for a blocked channel, on a watch page or its channel page, leaves it: the video is paused, shrunk with Back and its mini player closed (so it can't be resumed there), then home. Recommended videos ("Go to channel …") and titles that mention the channel don't count. |
| Shorts and channel pages in browsers | `youtube.com/shorts/…`, `youtube.com/@handle`, `/c/…` and `/user/…` are left like a blocked site. |
| Other YouTube apps | YouTube Kids, ReVanced/Vanced, NewPipe and forks, LibreTube, SkyTube, Grayjay, and any app with "YouTube" in its name are closed while YouTube blocks exist. YouTube Music and Studio are allowed. |

### Keeping the lists private

Settings hides your rules (names, sites, apps) and YouTube blocks until you confirm the phone's screen lock: fingerprint, PIN, pattern or password. They hide again as soon as Settings leaves view (home, another app, screen off). A rule editor left open is covered too, with its unsaved changes kept. With no screen lock set, *Show* opens them straight away. The "Not now." screen still names the site, app or rule you just tried to open.

### Closing the workarounds

Tamper protection is on **whenever any rule or YouTube block exists**. Rules can only be removed outside their hours, and lifetime rules and YouTube blocks never. So the only way to switch protection off is to wait until no rule is running and delete them all.

| Workaround | What stops it |
|---|---|
| Delete or edit the rule | A running rule is locked, and edits that loosen it are refused. Lifetime rules are permanent. |
| Turn off the accessibility service | Its settings page is closed as soon as it opens. Self-heal re-enables it if it's turned off any other way. |
| Force stop / clear storage / disable | The app's App info and Storage pages are closed as soon as they open. |
| Uninstall | Device admin makes Android refuse, the admin deactivation page is closed, and the uninstall dialog is closed. |
| Change the clock or time zone | If automatic date/time or time zone is off, **every schedule is enforced all day** until it's back on. Device owner also locks those settings. |
| Use another browser | It's paused while website rules or YouTube blocks are active. |
| Use another YouTube app | It's closed while YouTube blocks exist. |
| Different domain / mobile site | All subdomains are blocked, and presets include alternate domains. |
| Safe mode | Device owner blocks safe mode. |
| Guest user / new user / work profile | Device owner blocks them. |

Screens that are blocked are recognised by the app's name together with the phone's own localized "Force stop" / "Uninstall" / "Disable" button text. Ordinary settings pages, even ones that just list the app, stay usable.

### What can't be closed (honestly)

- **Factory reset** (e.g. from recovery mode) always works. That's how Android protects the device owner.
- **USB debugging** (`adb`) is left open on purpose, because it's the only way to install fixes to this app. With it, someone determined could revoke self-heal and switch the guard off. Turn off *Developer options* when you're not developing.
- **Without device owner, safe mode** starts the phone without third-party services, which would let someone deactivate the admin and uninstall. Enable device owner if that matters to you.
- **In-app browsers inside other apps** that aren't Chrome/Firefox custom tabs (e.g. a WebView inside a chat app) can't be read. Block the app itself if it matters.
- **A blocked channel's videos on the YouTube website**: a video's address (`/watch?v=…`) doesn't say who made it, and the guard doesn't read page content. Add `youtube.com` to a lifetime rule to leave the app as the only way in. Shorts and channel pages on the website are blocked.
- **YouTube's own screens change** with app updates. Detection was calibrated on YouTube 21.47 (English): Shorts by the player's view ids, channels by YouTube's English labels ("Subscribe to …"). If either stops working, the ids live in `YouTubeScreen` (`YouTubeGuard.kt`) and the label patterns in `Channels` (`core/YouTube.kt`). With YouTube in another language, only an exact name on the watch page is recognised.
- **Where YouTube hides the channel name**, a blocked channel can't be recognised: inside the Shorts player (block Shorts to cover those), in a video that autoplays next in full screen, behind an ad panel that covers the video details until it's closed, and in the muted previews that autoplay in feeds and search results. Turn off YouTube's *Settings → General → Playback in feeds* to stop those previews.
- Address-bar view ids change occasionally when browsers update. The guard has fallbacks, but if a browser stops being detected, add its id to `URL_BAR_IDS` in `Browsers.kt`.

## Project layout

```
core/      pure Kotlin: Rule, Schedule, Policy (locks, fail-closed clock), Domains, Presets, YouTube — unit-tested
data/      RuleStore (enforces locks on every write), Prefs, ClockGuard
guard/     GuardService (accessibility), BlockActivity, TamperDetector, Browsers, YouTubeGuard,
           DeviceOwner, SelfHeal, Enforcer (sync on boot/alarm/job), Setup
launcher/  home screen, app drawer, mindful pause
settings/  rules list, rule editor, YouTube blocks, setup checklist
```
