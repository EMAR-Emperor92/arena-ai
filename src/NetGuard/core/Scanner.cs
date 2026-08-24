// ---------------------------------------------------------------------------
// NetGuard - Scanner.cs  (Stage 9)
// Finds every interesting program / game on the machine:
//   1) Start Menu shortcuts (user + all users), resolved to their .exe target
//      via the WScript.Shell COM automation (present on every Windows).
//   2) Currently running processes (marked with a "running" chip).
// Results are de-duplicated case-insensitively and enriched with
// FileVersionInfo (display name / publisher) and a frozen WPF icon.
//
// Everything runs on a worker thread; the UI never blocks (Stage 13).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NetGuard.Core
{
    public sealed class AppEntry
    {
        public string Name = "";
        public string ExePath = "";
        public string Publisher = "";
        public bool IsGame;
        public bool IsRunning;
        public ImageSource Icon;      // frozen, thread-safe
    }

    public static class Scanner
    {
        private static readonly string[] SkipNameParts = new string[]
        {
            "unins", "uninstall", "help", "readme", "license", "crash", "report",
            "setup", "installer", "update", "updater"
        };

        public static List<AppEntry> Scan()
        {
            Dictionary<string, AppEntry> map = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);

            CollectStartMenu(map);
            CollectRunning(map);

            List<AppEntry> list = new List<AppEntry>(map.Values);
            list.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        /// <summary>Build a single entry for a user-picked exe ("Add program").</summary>
        public static AppEntry MakeManualEntry(string path)
        {
            Dictionary<string, AppEntry> map = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
            return AddExecutable(map, path, false);
        }

        // ---------------- start menu shortcuts ----------------
        private static void CollectStartMenu(Dictionary<string, AppEntry> map)
        {
            List<string> roots = new List<string>();
            TryAddDir(roots, Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
            TryAddDir(roots, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));
            // classic junction present on some Win7/8 machines
            TryAddDir(roots, Environment.GetFolderPath(Environment.SpecialFolder.Programs));
            TryAddDir(roots, Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));

            List<string> lnks = new List<string>();
            foreach (string root in roots)
            {
                try { CollectLnkFiles(root, lnks, 0); }
                catch (Exception) { }
            }

            object shell = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell", false);
                if (shellType != null) shell = Activator.CreateInstance(shellType);
            }
            catch (Exception) { }

            foreach (string lnk in lnks)
            {
                string target = shell != null ? ResolveShortcut(shell, lnk) : "";
                AddExecutable(map, target, PathContainsGames(lnk));
            }

            if (shell != null)
            {
                try
                {
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                }
                catch (Exception) { }
            }
        }

        private static string ResolveShortcut(object shell, string lnkPath)
        {
            try
            {
                dynamic sc = ((dynamic)shell).CreateShortcut(lnkPath);
                string target = (string)sc.TargetPath;
                if (sc != null)
                {
                    try { System.Runtime.InteropServices.Marshal.ReleaseComObject(sc); }
                    catch (Exception) { }
                }
                return target == null ? "" : target;
            }
            catch (Exception)
            {
                return "";
            }
        }

        private static void CollectLnkFiles(string dir, List<string> into, int depth)
        {
            if (depth > 5) return;
            string[] files = null;
            try { files = Directory.GetFiles(dir, "*.lnk"); }
            catch (Exception) { }
            if (files != null) into.AddRange(files);

            string[] subs = null;
            try { subs = Directory.GetDirectories(dir); }
            catch (Exception) { }
            if (subs == null) return;
            foreach (string s in subs)
            {
                CollectLnkFiles(s, into, depth + 1);
            }
        }

        private static void TryAddDir(List<string> roots, string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                dir = Path.GetFullPath(dir);
                if (!Directory.Exists(dir)) return;
                foreach (string existing in roots)
                {
                    if (string.Equals(existing, dir, StringComparison.OrdinalIgnoreCase)) return;
                }
                roots.Add(dir);
            }
            catch (Exception) { }
        }

        // ---------------- running processes ----------------
        private static void CollectRunning(Dictionary<string, AppEntry> map)
        {
            Process[] procs = null;
            try { procs = Process.GetProcesses(); }
            catch (Exception) { return; }

            foreach (Process p in procs)
            {
                try
                {
                    if (p.MainModule == null || p.MainModule.FileName == null) continue;
                    string path = p.MainModule.FileName;
                    AppEntry e = AddExecutable(map, path, false);
                    if (e != null) e.IsRunning = true;
                }
                catch (Exception)
                {
                    // access denied (system/elevated processes) - silently skipped
                }
                finally
                {
                    try { p.Dispose(); } catch (Exception) { }
                }
            }
        }

        // ---------------- shared add/filter logic ----------------
        // Pure enough to mirror-test: same target -> same entry, never a dupe.
        private static AppEntry AddExecutable(Dictionary<string, AppEntry> map, string targetPath, bool gameHint)
        {
            if (string.IsNullOrEmpty(targetPath)) return null;
            if (!targetPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            // keep Windows' own binaries out of the list (blocking them is risky noise)
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(winDir) &&
                targetPath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase)) return null;

            string full;
            try
            {
                if (!File.Exists(targetPath)) return null;
                full = Path.GetFullPath(targetPath);
            }
            catch (Exception) { return null; }

            string fileName = Path.GetFileName(full);
            string noExt = Path.GetFileNameWithoutExtension(fileName);
            foreach (string bad in SkipNameParts)
            {
                if (noExt.ToLowerInvariant().Contains(bad)) return null;
            }

            AppEntry existing;
            if (map.TryGetValue(full, out existing))
            {
                if (gameHint) existing.IsGame = true;
                return existing;
            }

            AppEntry e = new AppEntry();
            e.ExePath = full;
            e.Name = noExt;
            e.IsGame = gameHint || PathContainsGames(full);
            try
            {
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(full);
                if (!string.IsNullOrEmpty(vi.FileDescription)) e.Name = vi.FileDescription;
                if (!string.IsNullOrEmpty(vi.CompanyName)) e.Publisher = vi.CompanyName;
            }
            catch (Exception) { }
            e.Icon = ExtractIcon(full);
            map[full] = e;
            return e;
        }

        private static bool PathContainsGames(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.ToLowerInvariant();
            return p.Contains("\\games\\") || p.Contains("\\game\\") ||
                   p.Contains("steamapps") || p.Contains("epic games") || p.Contains("origin games");
        }

        private static ImageSource ExtractIcon(string path)
        {
            try
            {
                using (Iconico wrapper = new Iconico(path))
                {
                    if (wrapper.Icon == null) return null;
                    BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(
                        wrapper.Icon.Handle, System.Windows.Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    return bs;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Tiny IDisposable wrapper so the extracted HICON is always released.</summary>
        private sealed class Iconico : IDisposable
        {
            public Icon Icon;
            public Iconico(string path)
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            }
            public void Dispose()
            {
                if (Icon != null)
                {
                    try { Icon.Dispose(); } catch (Exception) { }
                    Icon = null;
                }
            }
        }
    }
}
