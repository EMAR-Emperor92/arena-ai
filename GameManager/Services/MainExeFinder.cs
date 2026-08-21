namespace ArenaGameManager.Services;

/// <summary>Heuristically locates the main .exe inside an install folder.</summary>
public static class MainExeFinder
{
    private const int MaxDepthFiles = 400;

    public static string? Find(string dir, string? appName)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;

        try
        {
            var top = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly).ToList();
            if (top.Count == 1) return top[0];
            if (top.Count > 1) return Best(top, appName);

            // fall back to a bounded recursive search
            var all = new List<string>();
            foreach (var file in Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories))
            {
                all.Add(file);
                if (all.Count >= MaxDepthFiles) break;
            }

            return all.Count > 0 ? Best(all, appName) : null;
        }
        catch
        {
            return null;
        }
    }

    private static string Best(List<string> exes, string? appName)
    {
        var key = (appName ?? "").ToLowerInvariant();
        return exes
            .OrderByDescending(e => Score(Path.GetFileNameWithoutExtension(e).ToLowerInvariant(), key))
            .ThenByDescending(e => new FileInfo(e).Length)
            .First();
    }

    private static double Score(string candidate, string key)
    {
        if (string.IsNullOrEmpty(key)) return 0.5;
        if (candidate.Equals(key, StringComparison.Ordinal)) return 1000;
        if (candidate.Contains(key, StringComparison.Ordinal)) return 100;
        if (key.Contains(candidate, StringComparison.Ordinal)) return 90;

        int distance = Levenshtein(candidate, key);
        double max = Math.Max(candidate.Length, key.Length);
        return max == 0 ? 0 : 1.0 - distance / max;
    }

    private static int Levenshtein(string a, string b)
    {
        var dp = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) dp[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) dp[0, j] = j;

        for (int i = 1; i <= a.Length; i++)
        for (int j = 1; j <= b.Length; j++)
        {
            int cost = a[i - 1] == b[j - 1] ? 0 : 1;
            dp[i, j] = Math.Min(Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), dp[i - 1, j - 1] + cost);
        }

        return dp[a.Length, b.Length];
    }
}
