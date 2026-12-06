using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using MyMinimalist.Core;

namespace MyMinimalist.Blocking;

/// <summary>
/// Puts blocked sites into the block lists that Chrome, Edge, Brave, Chromium and Firefox read from machine policy.
/// Unlike the hosts file these cover every subdomain, and the browser shows its own "blocked" page.
/// Entries put there by anyone else (an employer, say) are left alone.
/// </summary>
internal sealed class PolicyWriter
{
    private const string OwnedKey = AppInfo.StateKey + @"\PolicyEntries";

    /// <summary>
    /// Writes every browser's list for <paramref name="blockedDomains"/>, plus YouTube Shorts if
    /// <paramref name="blockShorts"/>; true if any changed.
    /// </summary>
    public bool Apply(IReadOnlyList<string> blockedDomains, bool blockShorts = false)
    {
        var changed = false;
        foreach (var browser in BrowserPolicies.All)
        {
            try
            {
                changed |= ApplyOne(browser, BrowserPolicies.Entries(browser, blockedDomains, blockShorts));
            }
            catch (Exception e)
            {
                Log.Warn($"Couldn't update the {browser.Name} block list: {e.Message}");
            }
        }
        if (changed)
        {
            Log.Info("Browser block lists updated.");
            // Chrome and Edge reload policy when told it changed; Firefox reads it when it starts.
            Task.Run(() =>
            {
                try
                {
                    Native.RefreshMachinePolicy();
                }
                catch (Exception e)
                {
                    Log.Warn("Policy refresh failed: " + e.Message);
                }
            });
        }
        return changed;
    }

    private static bool ApplyOne(BrowserPolicy browser, IReadOnlyList<string> desired)
    {
        using var owned = Registry.LocalMachine.CreateSubKey(OwnedKey);
        var previouslyOwned = owned.GetValue(browser.Name) as string[] ?? [];

        using var key = desired.Count > 0
            ? Registry.LocalMachine.CreateSubKey(browser.KeyPath)
            : Registry.LocalMachine.OpenSubKey(browser.KeyPath, writable: true);
        if (key is null)
        {
            if (previouslyOwned.Length > 0) owned.DeleteValue(browser.Name, throwOnMissingValue: false);
            return false;
        }

        var existing = ReadList(key);
        var (list, nowOwned) = BrowserPolicies.Merge(existing, previouslyOwned, desired);
        var changed = !existing.SequenceEqual(list);
        if (changed) WriteList(key, list);

        if (!previouslyOwned.SequenceEqual(nowOwned))
        {
            if (nowOwned.Count > 0) owned.SetValue(browser.Name, nowOwned.ToArray(), RegistryValueKind.MultiString);
            else owned.DeleteValue(browser.Name, throwOnMissingValue: false);
        }

        if (list.Count == 0 && key.ValueCount == 0 && key.SubKeyCount == 0)
        {
            key.Dispose();
            Registry.LocalMachine.DeleteSubKey(browser.KeyPath, throwOnMissingSubKey: false);
        }
        return changed;
    }

    /// <summary>The values named 1, 2, 3… in numeric order.</summary>
    private static List<string> ReadList(RegistryKey key) =>
        key.GetValueNames()
            .Select(name => (Ok: int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index), Index: index, Name: name))
            .Where(entry => entry.Ok)
            .OrderBy(entry => entry.Index)
            .Select(entry => key.GetValue(entry.Name) as string)
            .OfType<string>()
            .ToList();

    private static void WriteList(RegistryKey key, IReadOnlyList<string> list)
    {
        foreach (var name in key.GetValueNames())
        {
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out _)) key.DeleteValue(name, throwOnMissingValue: false);
        }
        for (var i = 0; i < list.Count; i++)
        {
            key.SetValue((i + 1).ToString(CultureInfo.InvariantCulture), list[i], RegistryValueKind.String);
        }
    }
}
