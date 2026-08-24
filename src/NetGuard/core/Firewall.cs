// ---------------------------------------------------------------------------
// NetGuard - Firewall.cs  (Stage 8)
// Internet cut/restore engine built on Windows Firewall (Vista+ INetFwPolicy2
// COM API) with an automatic netsh fallback. Works on Windows 7, 8, 8.1,
// 10 and 11 with the exact same code path.
//
// Safety design:
//  * Rules carry Grouping="NetGuard" so they are trivially identifiable.
//  * Rule names embed a short hash of the exe path  ->  unique + idempotent.
//  * Every operation is "remove-then-add" so rapid clicking can never
//    create duplicate rules (this is the classic one-click bug - tested).
//  * Firewall COM objects are always created on the calling thread
//    (background workers call into this class).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace NetGuard.Core
{
    /// <summary>Result of switching internet for one program.</summary>
    public enum FwResult
    {
        Ok,
        Denied,        // no admin rights / access denied
        Unavailable,   // firewall API missing on this machine
        Error
    }

    /// <summary>Per-path firewall state.</summary>
    public enum PathState
    {
        Allowed = 0,   // no NetGuard block rule
        Partial = 1,   // one direction blocked
        Blocked = 2    // inbound + outbound blocked
    }

    public sealed class PathStatus
    {
        public PathState State;
        public List<string> RuleNames = new List<string>();
    }

    public static class Firewall
    {
        public const string GroupTag = "NetGuard";
        private const string NamePrefix = "NetGuard Block";

        private static bool _comBroken = false;

        // ---------------- rule naming (pure, unit tested) ----------------
        /// <summary>Stable rule name for a program path, e.g.
        /// "NetGuard Block game [9f3a1c]". Same path -> same name.</summary>
        public static string BlockRuleName(string exePath)
        {
            return NamePrefix + " " + BaseName(exePath) + " [" + ShortHash(exePath) + "]";
        }

        public static string BaseName(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return "app";
            try
            {
                string b = System.IO.Path.GetFileNameWithoutExtension(exePath);
                if (string.IsNullOrEmpty(b)) b = "app";
                if (b.Length > 24) b = b.Substring(0, 24);
                return b;
            }
            catch (Exception) { return "app"; }
        }

        /// <summary>6 hex chars of SHA1 over the normalized path.</summary>
        public static string ShortHash(string exePath)
        {
            try
            {
                string key = (exePath == null ? "" : exePath).ToUpperInvariant();
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < 3; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch (Exception)
            {
                return "000000";
            }
        }

        /// <summary>True when the firewall COM API is usable.</summary>
        public static bool IsAvailable()
        {
            if (_comBroken) return false;
            try
            {
                object o = CreatePolicy();
                return o != null;
            }
            catch (Exception)
            {
                _comBroken = true;
                return false;
            }
        }

        private static object CreatePolicy()
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", false);
            if (t == null) return null;
            return Activator.CreateInstance(t);
        }

        // ---------------- queries ----------------

        /// <summary>Scan every firewall rule once and build a map of blocked paths.
        /// Runs on a worker thread; COM object is created on this very thread.</summary>
        public static Dictionary<string, PathStatus> ScanBlockedPaths()
        {
            Dictionary<string, PathStatus> map = new Dictionary<string, PathStatus>(StringComparer.OrdinalIgnoreCase);
            if (!IsAvailable()) return map;
            try
            {
                dynamic policy = CreatePolicy();
                if (policy == null) return map;
                foreach (object obj in (System.Collections.IEnumerable)policy.Rules)
                {
                    try
                    {
                        dynamic rule = obj;
                        bool isOurs = false;
                        try
                        {
                            string grp = (string)rule.Grouping;
                            string nm = (string)rule.Name;
                            isOurs = GroupTag.Equals(gpTrim(grp), StringComparison.OrdinalIgnoreCase)
                                     || (nm != null && nm.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase));
                        }
                        catch (Exception) { }
                        if (!isOurs) continue;

                        bool enabled = false;
                        try { enabled = (bool)rule.Enabled; } catch (Exception) { enabled = true; }
                        if (!enabled) continue;

                        int action = 1;
                        try { action = (int)rule.Action; } catch (Exception) { }
                        if (action != 0) continue;   // 0 = NET_FW_ACTION_BLOCK

                        string prog = null;
                        try { prog = (string)rule.ApplicationName; } catch (Exception) { }
                        if (string.IsNullOrEmpty(prog)) continue;

                        string name = null;
                        try { name = (string)rule.Name; } catch (Exception) { }
                        if (string.IsNullOrEmpty(name)) name = BlockRuleName(prog);

                        PathStatus st;
                        if (!map.TryGetValue(prog, out st))
                        {
                            st = new PathStatus();
                            st.State = PathState.Allowed;
                            map[prog] = st;
                        }
                        st.RuleNames.Add(name);
                        st.State = st.RuleNames.Count >= 2 ? PathState.Blocked : PathState.Partial;
                    }
                    catch (Exception)
                    {
                        // A single exotic rule must never abort the whole scan.
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("ScanBlockedPaths failed", ex);
            }
            return map;
        }

        private static string gpTrim(string s)
        {
            return s == null ? "" : s.Trim();
        }

        /// <summary>Is Windows Firewall enabled for the active profile?
        /// True / False / null(unknown).</summary>
        public static bool? FirewallEnabled()
        {
            try
            {
                dynamic policy = CreatePolicy();
                if (policy == null) return null;
                int current = (int)policy.CurrentProfileTypes;
                bool anyChecked = false;
                bool anyEnabled = false;
                // profiles: 1=Domain, 2=Private, 4=Public
                for (int bit = 1; bit <= 4; bit <<= 1)
                {
                    if ((current & bit) == 0) continue;
                    try
                    {
                        dynamic prof = policy.FirewallProfile[bit];
                        bool en = (bool)prof.Enabled;
                        anyChecked = true;
                        if (en) anyEnabled = true;
                    }
                    catch (Exception) { }
                }
                if (!anyChecked) return null;
                return anyEnabled;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---------------- mutations ----------------

        /// <summary>Block (or restore) internet for one program - both directions.</summary>
        public static FwResult SetInternetBlocked(string exePath, bool blocked)
        {
            if (string.IsNullOrEmpty(exePath)) return FwResult.Error;

            if (IsAvailable())
            {
                FwResult r = blocked ? ComBlock(exePath) : ComUnblock(exePath);
                if (r != FwResult.Unavailable) return r;
            }

            // netsh fallback (only when the COM API is missing entirely)
            return blocked ? NetshBlock(exePath) : NetshUnblock(exePath);
        }

        private static FwResult ComBlock(string exePath)
        {
            try
            {
                dynamic policy = CreatePolicy();
                if (policy == null) return FwResult.Unavailable;

                // remove any previous rules for this path -> idempotency
                RemovePathRulesCom(policy, exePath);

                string name = BlockRuleName(exePath);
                string desc = "Created by NetGuard - blocks internet for: " + exePath;

                policy.Rules.Add(MakeRule(name + " IN", exePath, desc, 1));
                policy.Rules.Add(MakeRule(name + " OUT", exePath, desc, 2));
                return FwResult.Ok;
            }
            catch (UnauthorizedAccessException) { return FwResult.Denied; }
            catch (System.Runtime.InteropServices.COMException cex)
            {
                if (cex.ErrorCode == unchecked((int)0x80070005)) return FwResult.Denied; // E_ACCESSDENIED
                Log.Error("ComBlock COM error " + cex.ErrorCode, cex);
                return FwResult.Error;
            }
            catch (Exception ex)
            {
                Log.Error("ComBlock failed", ex);
                return FwResult.Error;
            }
        }

        private static object MakeRule(string name, string exePath, string desc, int direction)
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwRule", false);
            if (t == null) throw new InvalidOperationException("HNetCfg.FwRule not registered");
            dynamic rule = Activator.CreateInstance(t);
            rule.Name = name;
            rule.Description = desc;
            rule.ApplicationName = exePath;
            rule.Grouping = GroupTag;
            rule.Direction = direction;   // 1 = inbound, 2 = outbound
            rule.Action = 0;              // NET_FW_ACTION_BLOCK
            rule.Enabled = true;
            rule.InterfaceTypes = "All";
            rule.Protocol = 256;          // NET_FW_IP_PROTOCOL_ANY
            return rule;
        }

        private static FwResult ComUnblock(string exePath)
        {
            try
            {
                dynamic policy = CreatePolicy();
                if (policy == null) return FwResult.Unavailable;
                RemovePathRulesCom(policy, exePath);
                return FwResult.Ok;
            }
            catch (UnauthorizedAccessException) { return FwResult.Denied; }
            catch (System.Runtime.InteropServices.COMException cex)
            {
                if (cex.ErrorCode == unchecked((int)0x80070005)) return FwResult.Denied;
                Log.Error("ComUnblock COM error", cex);
                return FwResult.Error;
            }
            catch (Exception ex)
            {
                Log.Error("ComUnblock failed", ex);
                return FwResult.Error;
            }
        }

        private static void RemovePathRulesCom(dynamic policy, string exePath)
        {
            List<string> doomed = new List<string>();
            foreach (object obj in (System.Collections.IEnumerable)policy.Rules)
            {
                try
                {
                    dynamic rule = obj;
                    string prog = null;
                    try { prog = (string)rule.ApplicationName; } catch (Exception) { }
                    if (!string.Equals(prog, exePath, StringComparison.OrdinalIgnoreCase)) continue;
                    bool isOurs = false;
                    try
                    {
                        string grp = gpTrim((string)rule.Grouping);
                        string nm = (string)rule.Name;
                        isOurs = GroupTag.Equals(grp, StringComparison.OrdinalIgnoreCase)
                                 || (nm != null && nm.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase));
                    }
                    catch (Exception) { }
                    if (!isOurs) continue;
                    string name = (string)rule.Name;
                    if (!string.IsNullOrEmpty(name)) doomed.Add(name);
                }
                catch (Exception) { }
            }
            foreach (string name in doomed)
            {
                try { policy.Rules.Remove(name); }
                catch (Exception ex) { Log.Warn("Rule remove failed for " + name + ": " + ex.Message); }
            }
        }

        /// <summary>Remove every NetGuard rule (safety hatch in the footer).</summary>
        public static FwResult RemoveAllNetGuardRules()
        {
            if (IsAvailable())
            {
                try
                {
                    dynamic policy = CreatePolicy();
                    if (policy == null) return FwResult.Unavailable;
                    List<string> doomed = new List<string>();
                    foreach (object obj in (System.Collections.IEnumerable)policy.Rules)
                    {
                        try
                        {
                            dynamic rule = obj;
                            string nm = null;
                            try { nm = (string)rule.Name; } catch (Exception) { }
                            if (nm == null || !nm.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                            doomed.Add(nm);
                        }
                        catch (Exception) { }
                    }
                    foreach (string name in doomed)
                    {
                        try { policy.Rules.Remove(name); } catch (Exception) { }
                    }
                    Log.Info("Removed " + doomed.Count + " NetGuard rules");
                    return FwResult.Ok;
                }
                catch (Exception ex)
                {
                    Log.Error("RemoveAllNetGuardRules failed", ex);
                    return FwResult.Error;
                }
            }
            return NetshUnblockAll();
        }

        // ---------------- netsh fallback ----------------

        private static FwResult NetshBlock(string exePath)
        {
            string name = BlockRuleName(exePath).Replace("\"", "");
            string prog = exePath.Replace("\"", "");
            // clean any previous rules first (idempotency), then add both directions
            NetshDelete(name, prog);
            NetshDelete(name + " IN", prog);
            NetshDelete(name + " OUT", prog);
            bool ok = RunNetsh("advfirewall firewall add rule name=\"" + name + " IN\" dir=in action=block program=\"" +
                               prog + "\" enable=yes", false);
            ok &= RunNetsh("advfirewall firewall add rule name=\"" + name + " OUT\" dir=out action=block program=\"" +
                           prog + "\" enable=yes", false);
            if (ok) return FwResult.Ok;
            // add failed: exit code 1 means either "no match" (impossible for add)
            // or access denied -> decide by elevation state, no text parsing needed.
            return Admin.IsElevated() ? FwResult.Error : FwResult.Denied;
        }

        private static FwResult NetshUnblock(string exePath)
        {
            string name = BlockRuleName(exePath).Replace("\"", "");
            string prog = exePath.Replace("\"", "");
            // Deletes may legitimately exit non-zero when no rule matched; if the
            // machine is not elevated, netsh would also refuse - report honestly.
            NetshDelete(name, prog);
            NetshDelete(name + " IN", prog);
            NetshDelete(name + " OUT", prog);
            return Admin.IsElevated() ? FwResult.Ok : FwResult.Denied;
        }

        private static void NetshDelete(string ruleName, string program)
        {
            RunNetsh("advfirewall firewall delete rule name=\"" + ruleName + "\" program=\"" + program + "\"", true);
        }

        private static FwResult NetshUnblockAll()
        {
            // netsh cannot delete by name wildcard; this only runs when the COM
            // API is entirely missing (virtually never) - report it honestly.
            Log.Warn("RemoveAll via netsh unsupported (COM firewall API missing)");
            return FwResult.Unavailable;
        }

        private static bool RunNetsh(string args, bool ignoreErrors)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Environment.SystemDirectory + "\\netsh.exe";
                psi.Arguments = args;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch (Exception) { } return false; }
                    if (p.ExitCode != 0 && !ignoreErrors)
                    {
                        Log.Warn("netsh failed (" + p.ExitCode + "): " + args + " -> " + output);
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("netsh exec failed: " + ex.Message);
                return ignoreErrors;
            }
        }
    }
}
