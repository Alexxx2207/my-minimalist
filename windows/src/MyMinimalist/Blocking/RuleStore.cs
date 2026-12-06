using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using MyMinimalist.Core;

namespace MyMinimalist.Blocking;

/// <summary>
/// The rules, kept by the service in two places: a file in ProgramData that only SYSTEM may write, and a copy in
/// the registry. Whichever was written last wins, and a lifetime rule found in either copy is always kept, so
/// deleting or editing one copy (with the service stopped) can't remove it. While the service runs, both copies
/// are rewritten whenever they stop matching what it holds.
/// </summary>
/// <remarks>Lock rules (what may be changed when) are checked by <see cref="Guard"/>, the only caller.</remarks>
internal sealed class RuleStore
{
    private const string RulesValue = "Rules";

    private long revision;
    private string document = "";

    public IReadOnlyList<Rule> Rules { get; private set; } = [];

    private static string FilePath => Path.Combine(AppInfo.DataDir, "rules.json");

    public void Load()
    {
        var fromFile = Parse(TryRead(() => File.ReadAllText(FilePath)));
        var fromRegistry = Parse(TryRead(ReadRegistry));

        var (primary, secondary) = (fromRegistry?.Revision ?? -1) > (fromFile?.Revision ?? -1)
            ? (fromRegistry, fromFile)
            : (fromFile, fromRegistry);
        var rules = primary?.Rules.ToList() ?? [];
        foreach (var rule in secondary?.Rules ?? [])
        {
            if (rule.Kind == RuleKind.Lifetime && rules.All(r => r.Id != rule.Id))
            {
                Log.Warn($"Lifetime rule \"{rule.Name}\" was missing from one copy of the rules; kept.");
                rules.Add(rule);
            }
        }
        Rules = rules;
        revision = Math.Max(primary?.Revision ?? 0, secondary?.Revision ?? 0);
        document = Document(revision, rules);
        Heal();
    }

    public void Write(IReadOnlyList<Rule> rules)
    {
        revision++;
        Rules = rules;
        document = Document(revision, rules);
        WriteFile();
        WriteRegistry();
    }

    /// <summary>Rewrites either copy if it was changed or deleted behind the service's back.</summary>
    public void Heal()
    {
        if (TryRead(() => File.ReadAllText(FilePath)) != document)
        {
            Try(WriteFile, "rules file");
        }
        if (TryRead(ReadRegistry) != document)
        {
            Try(WriteRegistry, "rules registry copy");
        }
    }

    /// <summary>Removes both copies and the data folder. Only when no rules exist (uninstalling).</summary>
    public void DeleteAll()
    {
        Rules = [];
        Try(() =>
        {
            using var key = Registry.LocalMachine.OpenSubKey(AppInfo.StateKey, writable: true);
            key?.DeleteValue(RulesValue, false);
        }, "rules registry copy");
        Try(() => Directory.Delete(AppInfo.DataDir, recursive: true), "data folder");
    }

    /// <summary>Creates the data folder so that only SYSTEM can change what's in it. Everyone can read it.</summary>
    public static void SecureDataDir()
    {
        var dir = new DirectoryInfo(AppInfo.DataDir);
        dir.Create();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.SetOwner(system);
        dir.SetAccessControl(security);
    }

    private void WriteFile()
    {
        Directory.CreateDirectory(AppInfo.DataDir);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, document);
        File.Move(temp, FilePath, overwrite: true);
    }

    private static string? ReadRegistry()
    {
        using var key = Registry.LocalMachine.OpenSubKey(AppInfo.StateKey);
        return key?.GetValue(RulesValue) as string;
    }

    private void WriteRegistry()
    {
        using var key = Registry.LocalMachine.CreateSubKey(AppInfo.StateKey);
        key.SetValue(RulesValue, document, RegistryValueKind.String);
    }

    private static string Document(long revision, IEnumerable<Rule> rules) =>
        new JsonObject { ["revision"] = revision, ["rules"] = RuleJson.ToJson(rules) }.ToJsonString();

    private static (long Revision, List<Rule> Rules)? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var o = JsonNode.Parse(text)!.AsObject();
            return ((long?)o["revision"] ?? 0, RuleJson.ListFromJson(o["rules"]));
        }
        catch (Exception e)
        {
            Log.Warn("A copy of the rules couldn't be read: " + e.Message);
            return null;
        }
    }

    private static string? TryRead(Func<string?> read)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Try(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Warn($"Couldn't write the {what}: {e.Message}");
        }
    }
}
