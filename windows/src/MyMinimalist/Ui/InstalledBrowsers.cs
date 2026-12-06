using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using MyMinimalist.Core;

namespace MyMinimalist.Ui;

/// <summary>Which of the browsers that read block lists from policy are installed, for the window's checklist.</summary>
internal static class InstalledBrowsers
{
    private const string AppPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";

    public static IReadOnlyList<string> Find() =>
        BrowserPolicies.All.Where(b => IsInstalled(b.ExeName)).Select(b => b.Name).ToList();

    private static bool IsInstalled(string exe)
    {
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using var key = hive.OpenSubKey(AppPaths + exe);
            if (key is not null) return true;
        }
        return false;
    }
}
