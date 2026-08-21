using System.Text.RegularExpressions;
using ArenaGameManager.Models;
using Microsoft.Win32;

namespace ArenaGameManager.Services;

/// <summary>Enumerates installed programs/games from the standard "Add/Remove Programs" registry keys.</summary>
public static class RegistryScanner
{
    private static readonly Regex QuotedPath = new(@"^\s*""([^""]+)""", RegexOptions.Compiled);

    public static List<AppInfo> Scan()
    {
        var apps = new List<AppInfo>();

        var bases = new List<RegistryKey?>();
        try { bases.Add(Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")); } catch { }
        try { bases.Add(Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall")); } catch { }
        try { bases.Add(Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")); } catch { }

        foreach (var baseKey in bases)
        {
            if (baseKey is null) continue;

            foreach (var subName in baseKey.GetSubKeyNames())
            {
                try
                {
                    using var sk = baseKey.OpenSubKey(subName);
                    if (sk is null) continue;

                    var displayName = sk.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(displayName)) continue;

                    // skip Windows components & child MSI entries
                    if (sk.GetValue("SystemComponent") is int sc && sc == 1) continue;
                    if (sk.GetValue("ParentKeyName") is string parent && !string.IsNullOrWhiteSpace(parent)) continue;

                    apps.Add(new AppInfo
                    {
                        Name = displayName.Trim(),
                        Publisher = sk.GetValue("Publisher") as string,
                        Version = sk.GetValue("DisplayVersion") as string,
                        InstallLocation = sk.GetValue("InstallLocation") as string,
                        ExePath = ParseExeFromDisplayIcon(sk.GetValue("DisplayIcon") as string),
                        Source = "رجیستری",
                        Category = AppCategory.Program
                    });
                }
                catch
                {
                    // skip unreadable entries
                }
            }

            baseKey.Dispose();
        }

        return apps;
    }

    private static string? ParseExeFromDisplayIcon(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;

        var m = QuotedPath.Match(displayIcon);
        if (m.Success) return m.Groups[1].Value;

        var comma = displayIcon.IndexOf(',');
        var path = comma >= 0 ? displayIcon[..comma] : displayIcon;
        return string.IsNullOrWhiteSpace(path) ? null : path.Trim();
    }
}
