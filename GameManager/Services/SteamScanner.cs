using System.Text.RegularExpressions;
using ArenaGameManager.Models;
using Microsoft.Win32;

namespace ArenaGameManager.Services;

/// <summary>Finds installed Steam games via libraryfolders.vdf + appmanifest_*.acf.</summary>
public static class SteamScanner
{
    private static readonly Regex PathRe = new("\"path\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex NameRe = new("\"name\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex DirRe = new("\"installdir\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);

    public static string? FindSteamPath()
    {
        var subKeys = new[] { @"Software\Valve\Steam", @"SOFTWARE\WOW6432Node\Valve\Steam" };
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var sub in subKeys)
            {
                try
                {
                    using var key = hive.OpenSubKey(sub);
                    if (key?.GetValue("SteamPath") is string p && !string.IsNullOrWhiteSpace(p))
                        return p;
                }
                catch { }
            }
        }

        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Directory.Exists(fallback) ? fallback : null;
    }

    public static List<AppInfo> Scan(string steamPath)
    {
        var result = new List<AppInfo>();

        var libraries = new List<string> { Path.Combine(steamPath, "steamapps") };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                foreach (Match m in PathRe.Matches(File.ReadAllText(vdf)))
                {
                    var lib = m.Groups[1].Value.Replace("\\\\", "\\");
                    libraries.Add(Path.Combine(lib, "steamapps"));
                }
            }
            catch { }
        }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(lib)) continue;

            foreach (var manifest in Directory.GetFiles(lib, "appmanifest_*.acf"))
            {
                try
                {
                    var content = File.ReadAllText(manifest);
                    var name = NameRe.Match(content).Groups[1].Value;
                    var installdir = DirRe.Match(content).Groups[1].Value;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installdir)) continue;

                    var install = Path.Combine(lib, "common", installdir);
                    if (!Directory.Exists(install)) continue;

                    result.Add(new AppInfo
                    {
                        Name = name,
                        InstallLocation = install,
                        ExePath = MainExeFinder.Find(install, name),
                        Source = "Steam",
                        Category = AppCategory.Game
                    });
                }
                catch { }
            }
        }

        return result;
    }
}
