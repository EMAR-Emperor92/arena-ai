using System.Security.Cryptography;
using System.Text;

namespace ArenaGameManager.Services;

/// <summary>
/// Directly drives Windows Firewall (INetFwPolicy2 / INetFwRules) via COM.
/// No "netsh", no "cmd.exe", no console window is ever created — exactly what
/// "cmd های در حال اجرا رو نشون نده" requires.
/// </summary>
public static class FirewallService
{
    private const string Prefix = "AGM_";
    private static readonly object Gate = new();

    private static dynamic? _policy;

    private static dynamic Policy
    {
        get
        {
            lock (Gate)
            {
                if (_policy is null)
                {
                    var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!;
                    _policy = Activator.CreateInstance(type)!;
                }
                return _policy;
            }
        }
    }

    /// <summary>Stable rule name derived from the executable path.</summary>
    public static string RuleName(string exePath)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(exePath.Trim().ToLowerInvariant()));
        return Prefix + Convert.ToHexString(hash)[..16];
    }

    /// <summary>Collects the executable paths currently blocked by our rules, in one pass.</summary>
    public static HashSet<string> GetBlockedExePaths()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            dynamic rules = Policy.Rules;
            foreach (dynamic rule in rules)
            {
                try
                {
                    string? name = rule.Name as string;
                    if (string.IsNullOrEmpty(name) || !name.StartsWith(Prefix, StringComparison.Ordinal))
                        continue;

                    string? app = rule.ApplicationName as string;
                    if (!string.IsNullOrEmpty(app))
                        set.Add(app);
                }
                catch
                {
                    // ignore individual malformed rules
                }
            }
        }
        catch
        {
            // firewall unavailable (rare) — return empty set
        }
        return set;
    }

    public static bool IsBlocked(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        try
        {
            dynamic rules = Policy.Rules;
            dynamic rule = rules.Item(RuleName(exePath));
            return rule.Enabled == true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// blocked = true  -> add an outbound BLOCK rule for the executable.
    /// blocked = false -> remove our block rule (internet allowed again).
    /// </summary>
    public static (bool ok, string message) SetBlocked(string exePath, bool blocked)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return (false, "فایل اجرایی مشخص نشده است.");

        try
        {
            dynamic policy = Policy;
            dynamic rules = policy.Rules;
            string name = RuleName(exePath);

            if (!blocked)
            {
                try { rules.Remove(name); } catch { /* not present */ }
                return (true, "دسترسی اینترنت آزاد شد.");
            }

            // refresh the rule so re-blocking the same path always works
            try { rules.Remove(name); } catch { /* not present */ }

            var ruleType = Type.GetTypeFromProgID("HNetCfg.FWRule", true)!;
            dynamic rule = Activator.CreateInstance(ruleType)!;

            rule.Name = name;
            rule.Description = "Arena Game Manager — مسدودسازی دسترسی اینترنت برای این برنامه";
            rule.ApplicationName = exePath;
            rule.Protocol = 256;        // NET_FW_IP_PROTOCOL_ANY
            rule.Action = 0;            // NET_FW_ACTION_BLOCK
            rule.Direction = 2;         // NET_FW_RULE_DIR_OUT (outbound)
            rule.Enabled = true;
            rule.InterfaceTypes = "All";
            rule.Profiles = 0x7FFFFFFF; // all profiles (Domain/Private/Public)

            rules.Add(rule);
            return (true, "دسترسی اینترنت مسدود شد.");
        }
        catch (Exception ex)
        {
            return (false, "خطا در اعمال قانون فایروال: " + ex.Message);
        }
    }
}
