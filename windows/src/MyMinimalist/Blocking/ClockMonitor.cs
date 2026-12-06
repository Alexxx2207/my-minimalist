using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using Microsoft.Win32;
using MyMinimalist.Core;

namespace MyMinimalist.Blocking;

/// <summary>
/// Decides whether the clock can be trusted, and what "now" means for schedules.
/// </summary>
/// <remarks>
/// <para><b>The clock.</b> Setting it by hand is noticed (see <see cref="JumpDetector"/>) and every schedule is then
/// enforced around the clock until it matches network time again. The clock is also checked against network time at
/// start-up, every half hour and whenever the network changes, which catches a clock changed while Windows was off.
/// Without a network there's nothing to check against, but there's also nothing to browse.</para>
/// <para><b>The time zone.</b> Schedules follow the time zone they were set in. Changing the time zone by hand doesn't
/// move them, so it can't be used to dodge one. With "Set time zone automatically" on, or while no scheduled rule
/// exists, they follow the computer's time zone.</para>
/// </remarks>
internal sealed class ClockMonitor : IDisposable
{
    private static readonly TimeSpan AllowedOffset = TimeSpan.FromMinutes(5);
    private const string SteppedValue = "ClockChanged";
    private const string LastSeenValue = "LastSeenUtc";
    private const string ZoneValue = "ScheduleTimeZone";

    private readonly object gate = new();
    private readonly JumpDetector detector = new();
    private readonly AutoResetEvent verifyNow = new(false);
    private Action onChange = () => { };
    private Thread? verifier;
    private volatile bool stopping;
    private bool stepped;
    private string? pinnedZone;
    private string currentZone = "";
    private TimeZoneInfo zone = TimeZoneInfo.Local;
    private DateTime lastPersistedUtc = DateTime.MinValue;

    public bool Trusted
    {
        get { lock (gate) return !stepped; }
    }

    /// <summary>The time zone schedules follow, as Windows names it.</summary>
    public string ZoneName
    {
        get { lock (gate) return zone.DisplayName; }
    }

    /// <summary>True if schedules follow a different time zone from the one Windows is set to.</summary>
    public bool ZoneDiffers
    {
        get { lock (gate) return pinnedZone is not null && pinnedZone != currentZone; }
    }

    /// <summary>The local time schedules are checked against.</summary>
    public DateTime Now()
    {
        lock (gate) return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
    }

    public void Start(Action changed)
    {
        onChange = changed;
        using (var key = Registry.LocalMachine.OpenSubKey(AppInfo.StateKey))
        {
            stepped = key?.GetValue(SteppedValue) is int flag && flag != 0;
            pinnedZone = key?.GetValue(ZoneValue) as string;
            if (key?.GetValue(LastSeenValue) is long lastSeen &&
                DateTime.UtcNow < DateTime.FromBinary(lastSeen) - AllowedOffset)
            {
                stepped = true; // the clock went back while Windows was off
                Log.Warn("The clock is earlier than when the service last ran.");
            }
        }
        if (pinnedZone is not null) zone = Resolve(pinnedZone) ?? TimeZoneInfo.Local;
        detector.Observe(DateTime.UtcNow, Environment.TickCount64);

        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        verifier = new Thread(VerifyLoop) { IsBackground = true, Name = "clock check" };
        verifier.Start();
    }

    /// <summary>Called on every guard tick: notices clock changes and keeps the schedule time zone current.</summary>
    public void Observe(IReadOnlyList<Rule> rules)
    {
        lock (gate)
        {
            var wall = DateTime.UtcNow;
            if (detector.Observe(wall, Environment.TickCount64) && !stepped)
            {
                stepped = true;
                Persist();
                Log.Warn("The clock was changed by hand. Every schedule is on until it matches network time.");
                verifyNow.Set();
            }

            TimeZoneInfo.ClearCachedData();
            var local = TimeZoneInfo.Local;
            currentZone = ZoneKey(local);
            var hasSchedules = rules.Any(r => r.Kind == RuleKind.Schedule);
            var next = AutomaticTimeZone() || !hasSchedules || pinnedZone is null ? currentZone : pinnedZone!;
            if (next != pinnedZone)
            {
                pinnedZone = next;
                zone = Resolve(next) ?? local;
                Persist();
                Log.Info($"Schedules follow {zone.DisplayName}.");
            }

            if (wall - lastPersistedUtc > TimeSpan.FromMinutes(1)) Persist();
        }
    }

    /// <summary>After sleep the tick count and the clock may disagree for innocent reasons.</summary>
    public void Rebaseline()
    {
        lock (gate) detector.Reset();
        verifyNow.Set();
    }

    public void Dispose()
    {
        stopping = true;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        verifyNow.Set();
        verifier?.Join(TimeSpan.FromSeconds(2));
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => verifyNow.Set();

    private void VerifyLoop()
    {
        var wait = TimeSpan.Zero;
        while (!stopping)
        {
            verifyNow.WaitOne(wait);
            if (stopping) return;
            Thread.Sleep(TimeSpan.FromSeconds(3)); // let a network that just came up settle
            Verify();
            lock (gate) wait = stepped ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(30);
        }
    }

    private void Verify()
    {
        var offset = Sntp.Offset();
        if (offset is null) return; // offline: nothing to compare with
        var right = offset.Value.Duration() < AllowedOffset;
        lock (gate)
        {
            if (stepped == !right) return;
            stepped = !right;
            Persist();
        }
        if (right) Log.Info("The clock matches network time again.");
        else Log.Warn($"The clock is {offset.Value.Duration():g} off network time. Every schedule is on until it's right.");
        onChange();
    }

    private void Persist()
    {
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(AppInfo.StateKey);
            key.SetValue(SteppedValue, stepped ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(LastSeenValue, DateTime.UtcNow.ToBinary(), RegistryValueKind.QWord);
            if (pinnedZone is not null) key.SetValue(ZoneValue, pinnedZone, RegistryValueKind.String);
            lastPersistedUtc = DateTime.UtcNow;
        }
        catch (Exception e)
        {
            Log.Warn("Couldn't save the clock state: " + e.Message);
        }
    }

    /// <summary>"Set time zone automatically" in Settings: the tzautoupdate service on manual start (3) rather than disabled (4).</summary>
    private static bool AutomaticTimeZone() =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\tzautoupdate", "Start", 4) is int start && start == 3;

    /// <summary>The zone id, plus whether "Adjust for daylight saving time automatically" was off.</summary>
    private static string ZoneKey(TimeZoneInfo local) =>
        local.SupportsDaylightSavingTime ? local.Id : local.Id + "|nodst";

    private static TimeZoneInfo? Resolve(string key)
    {
        try
        {
            var parts = key.Split('|');
            var found = TimeZoneInfo.FindSystemTimeZoneById(parts[0]);
            if (parts.Length > 1 && parts[1] == "nodst" && found.SupportsDaylightSavingTime)
            {
                found = TimeZoneInfo.CreateCustomTimeZone(found.Id + " (no DST)", found.BaseUtcOffset, found.DisplayName, found.StandardName);
            }
            return found;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
