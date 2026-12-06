using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using MyMinimalist.Core;

namespace MyMinimalist.Ipc;

/// <summary>What the service reported, as seen by the window and tray agent.</summary>
internal sealed class ServiceState
{
    public const string NowFormat = "yyyy-MM-ddTHH:mm:ss";

    private long fetchedAt;

    public required string Version { get; init; }

    public required IReadOnlyList<Rule> Rules { get; init; }

    /// <summary>
    /// The service's idea of the local time when this was fetched. Schedules follow the time zone they were set in,
    /// which may differ from the taskbar clock if the time zone was changed by hand.
    /// </summary>
    public required DateTime ServiceNow { get; init; }

    public required bool ClockTrusted { get; init; }

    public required string ZoneName { get; init; }

    public required bool ZoneDiffers { get; init; }

    public string? HostsError { get; init; }

    /// <summary><see cref="ServiceNow"/> moved on by the time since the fetch.</summary>
    public DateTime Now => ServiceNow + Stopwatch.GetElapsedTime(fetchedAt);

    public Policy Policy() => new(Rules, Now, ClockTrusted);

    public static ServiceState? Parse(JsonObject o)
    {
        try
        {
            if ((bool?)o["ok"] != true) return null;
            return new ServiceState
            {
                fetchedAt = Stopwatch.GetTimestamp(),
                Version = (string?)o["version"] ?? "",
                Rules = RuleJson.ListFromJson(o["rules"]),
                ServiceNow = DateTime.ParseExact((string)o["now"]!, NowFormat, CultureInfo.InvariantCulture),
                ClockTrusted = (bool?)o["clockTrusted"] ?? false,
                ZoneName = (string?)o["zone"] ?? "",
                ZoneDiffers = (bool?)o["zoneDiffers"] ?? false,
                HostsError = (string?)o["hostsError"],
            };
        }
        catch (Exception)
        {
            return null;
        }
    }
}
