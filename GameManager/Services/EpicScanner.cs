using System.Text.Json;
using ArenaGameManager.Models;

namespace ArenaGameManager.Services;

/// <summary>Finds installed Epic Games Store titles via the launcher's .item manifests.</summary>
public static class EpicScanner
{
    public static List<AppInfo> Scan()
    {
        var result = new List<AppInfo>();

        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        if (!Directory.Exists(manifests)) return result;

        foreach (var file in Directory.GetFiles(manifests, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;

                var name = root.TryGetProperty("DisplayName", out var dn) ? dn.GetString() : null;
                var install = root.TryGetProperty("InstallLocation", out var il) ? il.GetString() : null;
                var launch = root.TryGetProperty("LaunchExecutable", out var le) ? le.GetString() : null;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(install)) continue;

                string? exe = null;
                if (!string.IsNullOrWhiteSpace(launch))
                {
                    var candidate = Path.Combine(install, launch.Replace('/', '\\'));
                    if (File.Exists(candidate)) exe = candidate;
                }
                exe ??= MainExeFinder.Find(install, name);

                result.Add(new AppInfo
                {
                    Name = name,
                    InstallLocation = install,
                    ExePath = exe,
                    Source = "Epic",
                    Category = AppCategory.Game
                });
            }
            catch { }
        }

        return result;
    }
}
