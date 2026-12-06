using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MyMinimalist.Core;
using MyMinimalist.Ipc;

namespace MyMinimalist.Blocking;

/// <summary>
/// The heart of the service. Every 15 seconds, at every schedule boundary, and whenever something changes, it works
/// out what is blocked and makes the hosts file and browser block lists say so, putting back anything that was edited
/// away. It answers the window's requests, and every change to a rule goes through the locks in <see cref="Policy"/>.
/// </summary>
/// <remarks>
/// Stopping the service (only possible for SYSTEM, see <see cref="Hardening"/>) leaves the blocks as they are: they live
/// in the hosts file and the registry, not in this process.
/// </remarks>
internal sealed class Guard
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan HealInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan AgentInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan BoundaryMargin = TimeSpan.FromMilliseconds(250);
    private const int MaxRules = 200;
    private const int MaxSitesPerRule = 1000;
    private const int MaxChannelsPerRule = 1000;
    private const int MaxNameLength = 80;

    private readonly object gate = new();
    private readonly RuleStore store = new();
    private readonly ClockMonitor clock = new();
    private readonly HostsWriter hosts = new();
    private readonly PolicyWriter policies = new();
    private readonly AgentLauncher agents = new();
    private readonly AutoResetEvent kick = new(false);
    private readonly PipeServer pipe;
    private Thread? loop;
    private volatile bool stopping;
    private bool released;
    private bool hardened;
    private DateTime lastHeal = DateTime.MinValue;
    private DateTime lastAgents = DateTime.MinValue;
    private string lastSummary = "";

    public Guard() => pipe = new PipeServer(Handle);

    private static string LogPath => Path.Combine(AppInfo.DataDir, "service.log");

    public void Start()
    {
        Log.Init(LogPath);
        Safely(RuleStore.SecureDataDir, "secure the data folder");
        Log.Info($"Service {AppInfo.Version} starting.");
        Safely(store.Load, "load the rules");
        clock.Start(Kick);
        hosts.Watch(Kick);
        pipe.Start();
        loop = new Thread(Run) { IsBackground = true, Name = "guard" };
        loop.Start();
    }

    public void Stop()
    {
        stopping = true;
        kick.Set();
        loop?.Join(TimeSpan.FromSeconds(5));
        pipe.Dispose();
        clock.Dispose();
        hosts.Dispose();
        Log.Info("Service stopped. The blocks stay in place.");
    }

    public void Kick() => kick.Set();

    public void OnResume()
    {
        clock.Rebaseline();
        Kick();
    }

    private void Run()
    {
        Hardening.CleanUpOldFiles();
        while (!stopping)
        {
            var wait = TickInterval;
            try
            {
                wait = Tick();
            }
            catch (Exception e)
            {
                Log.Error("Check failed", e);
            }
            kick.WaitOne(wait);
        }
    }

    private TimeSpan Tick()
    {
        lock (gate)
        {
            clock.Observe(store.Rules);
            var policy = CurrentPolicy();
            if (!released)
            {
                store.Heal();
                hosts.Apply(policy.BlockedDomains);
                policies.Apply(policy.BlockedDomains, policy.BlocksShorts);

                var now = DateTime.UtcNow;
                if (!hardened)
                {
                    Safely(Hardening.Apply, "protect the service");
                    hardened = true;
                    lastHeal = now;
                }
                else if (now - lastHeal > HealInterval)
                {
                    Safely(Hardening.HealConfig, "check the service configuration");
                    lastHeal = now;
                }
                if (policy.ProtectionActive && now - lastAgents > AgentInterval)
                {
                    Safely(agents.Ensure, "start the tray agent");
                    lastAgents = now;
                }
            }

            var summary = $"{policy.BlockedDomains.Count} site(s) and {policy.BlockedChannels.Count} channel(s) blocked " +
                $"by {policy.ActiveRules.Count} of {policy.Rules.Count} rule(s)" +
                (policy.BlocksShorts ? ", Shorts blocked" : "") +
                (policy.ClockTrusted ? "" : ", clock untrusted");
            if (summary != lastSummary)
            {
                Log.Info(summary);
                lastSummary = summary;
            }
            return UntilNextCheck(policy);
        }
    }

    private Policy CurrentPolicy() => new(store.Rules, clock.Now(), clock.Trusted);

    /// <summary>The regular interval, or sooner if a schedule switches before then.</summary>
    private static TimeSpan UntilNextCheck(Policy policy)
    {
        if (policy.NextTransition() is not DateTime next) return TickInterval;
        var until = next - policy.Now + BoundaryMargin;
        if (until < BoundaryMargin) return BoundaryMargin;
        return until < TickInterval ? until : TickInterval;
    }

    // ---- Requests from the window and tray agent ----------------------------------------------------

    private JsonObject Handle(JsonObject request) => (string?)request["op"] switch
    {
        "state" => State(),
        "save" => Save(request["rule"]),
        "delete" => Delete((string?)request["id"]),
        "release" => Release(),
        "restart" => Restart(),
        _ => Fail("Unknown request."),
    };

    private JsonObject State()
    {
        lock (gate)
        {
            var policy = CurrentPolicy();
            return new JsonObject
            {
                ["ok"] = true,
                ["version"] = AppInfo.Version,
                ["now"] = policy.Now.ToString(ServiceState.NowFormat, CultureInfo.InvariantCulture),
                ["clockTrusted"] = policy.ClockTrusted,
                ["zone"] = clock.ZoneName,
                ["zoneDiffers"] = clock.ZoneDiffers,
                ["hostsError"] = hosts.LastError,
                ["rules"] = RuleJson.ToJson(store.Rules),
            };
        }
    }

    private JsonObject Save(JsonNode? node)
    {
        Rule rule;
        try
        {
            rule = Sanitize(RuleJson.FromJson(node));
        }
        catch (FormatException e)
        {
            Log.Warn("Rejected a rule: " + e.Message);
            return Result("invalid");
        }

        lock (gate)
        {
            if (rule.IsEmpty) return Result("empty");
            var rules = store.Rules;
            var existing = rules.FirstOrDefault(r => r.Id == rule.Id);
            if (existing is null && rules.Count >= MaxRules) return Result("invalid");
            if (existing is not null && !CurrentPolicy().CanReplace(existing, rule)) return Result("locked");

            // The creation date is shown as "since …" on lifetime rules, so the window can't set it.
            rule = rule with { CreatedAt = existing?.CreatedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            var updated = existing is null
                ? rules.Append(rule).ToList()
                : rules.Select(r => r.Id == rule.Id ? rule : r).ToList();
            store.Write(updated);
            Log.Info($"Rule \"{rule.Name}\" {(existing is null ? "added" : "updated")}: {rule.Kind}, " +
                $"{rule.Domains.Count} site(s), {rule.Channels.Count} channel(s){(rule.BlockShorts ? ", Shorts" : "")}.");

            if (released)
            {
                // Someone released the service for uninstalling, then added a rule instead.
                released = false;
                hardened = false;
                Log.Init(LogPath);
                Safely(RuleStore.SecureDataDir, "secure the data folder");
            }
        }
        Kick();
        return Result("saved");
    }

    private JsonObject Delete(string? id)
    {
        lock (gate)
        {
            var rule = store.Rules.FirstOrDefault(r => r.Id == id);
            if (rule is null) return Result("notfound");
            if (!CurrentPolicy().CanDelete(rule)) return Result("locked");
            store.Write(store.Rules.Where(r => r.Id != id).ToList());
            Log.Info($"Rule \"{rule.Name}\" deleted.");
        }
        Kick();
        return Result("deleted");
    }

    /// <summary>Uninstalling: allowed only once no rules exist. Removes every block and lets administrators stop the service.</summary>
    private JsonObject Release()
    {
        lock (gate)
        {
            if (store.Rules.Count > 0)
            {
                return Fail("Rules still exist, so my minimalist can't be removed. Delete them first: scheduled rules " +
                    "can be deleted outside their hours. Lifetime rules can't be deleted.");
            }
            released = true;
            hosts.Apply([]);
            policies.Apply([]);
            Safely(Hardening.Release, "release the service");
            store.DeleteAll();
            Log.Info("Released for uninstalling.");
            Log.Init(null); // the data folder is gone
        }
        return new JsonObject { ["ok"] = true };
    }

    /// <summary>The installer asks for this after putting a new version in place. Windows starts the service again.</summary>
    private static JsonObject Restart()
    {
        Log.Info("Restarting to load an update.");
        Task.Run(async () =>
        {
            await Task.Delay(500).ConfigureAwait(false);
            Environment.Exit(1);
        });
        return new JsonObject { ["ok"] = true };
    }

    /// <summary>Never trust the window: re-check every site and channel, and keep names and sizes sane.</summary>
    private static Rule Sanitize(Rule rule)
    {
        if (rule.Id.Length is 0 or > 64 || !rule.Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new FormatException("Bad rule id.");
        }
        if (rule.Domains.Count > MaxSitesPerRule) throw new FormatException("Too many sites.");
        if (rule.Channels.Count > MaxChannelsPerRule) throw new FormatException("Too many channels.");
        var domains = rule.Domains
            .Select(d => Domains.NormalizeEntry(d) ?? throw new FormatException($"'{d}' isn't a web address."))
            .ToList();
        var channels = rule.Channels
            .Select(c => YouTube.ParseInput(c) ?? throw new FormatException($"'{c}' isn't a channel."))
            .ToList();
        var name = rule.Name.Trim();
        if (name.Length > MaxNameLength) name = name[..MaxNameLength];
        if (name.Length == 0) name = "Focus";
        return rule with { Name = name, Domains = domains, Channels = channels };
    }

    private static JsonObject Result(string result) => new() { ["ok"] = true, ["result"] = result };

    private static JsonObject Fail(string error) => new() { ["ok"] = false, ["error"] = error };

    private static void Safely(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error("Couldn't " + what, e);
        }
    }
}
