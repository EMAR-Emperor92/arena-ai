using ArenaGameManager.Models;

namespace ArenaGameManager.Services;

/// <summary>Scans every installed program & game (registry + Steam + Epic) and classifies each entry.</summary>
public static class InstalledAppsScanner
{
    private static readonly string[] GamePublishers =
    {
        "valve", "steam", "epic games", "ubisoft", "electronic arts", "ea sports",
        "activision", "blizzard", "bethesda", "rockstar", "take-two", "2k", "square enix",
        "capcom", "sega", "bandai namco", "konami", "koei tecmo", "cd projekt", "cdprojekt",
        "paradox", "wargaming", "riot games", "mojang", "xbox game studios", "microsoft studios",
        "gog.com", "gog", "devolver", "team17", "focus", "thq", "gearbox", "bungie",
        "505 games", "warner bros. games", "warner brothers", "nintendo", "kakao games",
        "ncsoft", "nexon", "my.com", "hi-rez", "id software", "remnant", "larian", "fromsoftware"
    };

    public static List<AppInfo> ScanApps()
    {
        var apps = new List<AppInfo>();
        var steamCommon = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var epicLocations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var steamPath = SteamScanner.FindSteamPath();
            if (steamPath is not null)
            {
                foreach (var game in SteamScanner.Scan(steamPath))
                {
                    apps.Add(game);
                    if (!string.IsNullOrWhiteSpace(game.InstallLocation))
                        steamCommon.Add(game.InstallLocation);
                }
            }
        }
        catch { }

        try
        {
            foreach (var game in EpicScanner.Scan())
            {
                apps.Add(game);
                if (!string.IsNullOrWhiteSpace(game.InstallLocation))
                    epicLocations.Add(game.InstallLocation);
            }
        }
        catch { }

        try
        {
            foreach (var app in RegistryScanner.Scan())
            {
                bool isGame =
                    IsUnderAny(app, steamCommon) ||
                    IsUnderAny(app, epicLocations) ||
                    LooksLikeGame(app);

                app.Category = isGame ? AppCategory.Game : AppCategory.Program;
                apps.Add(app);
            }
        }
        catch { }

        return Dedupe(apps);
    }

    private static bool IsUnderAny(AppInfo app, HashSet<string> dirs)
    {
        if (dirs.Count == 0) return false;

        var path = app.ExePath ?? app.InstallLocation;
        if (string.IsNullOrWhiteSpace(path)) return false;

        return dirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase));
    }

    private static bool LooksLikeGame(AppInfo app)
    {
        var publisher = app.Publisher ?? "";
        if (!string.IsNullOrWhiteSpace(publisher) &&
            GamePublishers.Any(p => publisher.Contains(p, StringComparison.OrdinalIgnoreCase)))
            return true;

        var path = (app.ExePath ?? app.InstallLocation ?? "");
        if (path.Contains("steamapps\\common", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("Epic Games", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static List<AppInfo> Dedupe(List<AppInfo> apps)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AppInfo>();

        foreach (var app in apps)
        {
            var key = !string.IsNullOrWhiteSpace(app.ExePath)
                ? "exe:" + app.ExePath.Trim()
                : "name:" + (app.Name + "|" + app.Publisher).Trim();

            if (seen.Add(key))
                result.Add(app);
        }

        return result;
    }
}
