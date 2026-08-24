// ---------------------------------------------------------------------------
// NetGuard - TestMain.cs (Stage 19, Windows side)
// Console runner that executes the same logic matrix as tests/verify_logic.py,
// but against the REAL compiled C# code. Build:
//     tools\build.cmd        (app)   then  csc this file with core sources, or
//     dotnet run --project tests\NetGuard.Tests
// Exit code 0 = all green.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Reflection;
using NetGuard.Core;

namespace NetGuard.Tests
{
    public static class TestMain
    {
        private static int _pass;
        private static int _fail;

        private static void Check(string name, bool ok)
        {
            if (ok) { _pass++; Console.WriteLine("  [PASS] " + name); }
            else { _fail++; Console.WriteLine("  [FAIL] " + name); }
        }

        public static int Main()
        {
            Console.WriteLine("== NetGuard logic tests ==");

            // ---- Windows classification matrix ----
            Check("Win7 RTM", OsInfo.Classify(6, 1, 7600) == WindowsKind.Win7);
            Check("Win7 SP1", OsInfo.Classify(6, 1, 7601) == WindowsKind.Win7);
            Check("Win8", OsInfo.Classify(6, 2, 9200) == WindowsKind.Win8);
            Check("Win8.1", OsInfo.Classify(6, 3, 9600) == WindowsKind.Win81);
            Check("Win10 TH1", OsInfo.Classify(10, 0, 10240) == WindowsKind.Win10);
            Check("Win10 22H2", OsInfo.Classify(10, 0, 19045) == WindowsKind.Win10);
            Check("Win11 21H2", OsInfo.Classify(10, 0, 22000) == WindowsKind.Win11);
            Check("Win11 23H2", OsInfo.Classify(10, 0, 22631) == WindowsKind.Win11);
            Check("Vista older", OsInfo.Classify(6, 0, 6002) == WindowsKind.Older);
            Check("XP older", OsInfo.Classify(5, 1, 2600) == WindowsKind.Older);
            Check("Mica gate 22621", OsInfo.SupportsMica(WindowsKind.Win11, 22621));
            Check("Mica gate 22000=false", !OsInfo.SupportsMica(WindowsKind.Win11, 22000));

            // ---- runtime detection sanity ----
            OsInfo os = OsInfo.Detect();
            Check("detect returns something", os != null && os.Major > 0);
            Check("running on a supported Windows",
                os.Kind != WindowsKind.Older || Environment.OSVersion.Version.Major >= 6);

            // ---- visual tier matrix ----
            VisualProfile p7 = VisualProfile.Resolve(WindowsKind.Win7, 7601, GraphicsPref.Auto, false, false);
            VisualProfile p8 = VisualProfile.Resolve(WindowsKind.Win8, 9200, GraphicsPref.Auto, false, false);
            VisualProfile p81 = VisualProfile.Resolve(WindowsKind.Win81, 9600, GraphicsPref.Auto, false, false);
            VisualProfile p10 = VisualProfile.Resolve(WindowsKind.Win10, 19045, GraphicsPref.Auto, false, false);
            VisualProfile p11 = VisualProfile.Resolve(WindowsKind.Win11, 22631, GraphicsPref.Auto, false, false);
            Check("Win7 tier glass", p7.Tier == VisualTier.Glass);
            Check("Win8 tier flat", p8.Tier == VisualTier.Flat);
            Check("Win8.1 tier flat", p81.Tier == VisualTier.Flat);
            Check("Win10 tier acrylic", p10.Tier == VisualTier.Acrylic);
            Check("Win11 tier mica", p11.Tier == VisualTier.Mica);
            Check("Win11 rounder cards than Win8", p11.CardRadius > p81.CardRadius);
            VisualProfile low = VisualProfile.Resolve(WindowsKind.Win11, 22631, GraphicsPref.Low, false, false);
            Check("low graphics forces flat", low.Tier == VisualTier.Flat);
            VisualProfile hc = VisualProfile.Resolve(WindowsKind.Win10, 19045, GraphicsPref.Auto, true, false);
            Check("high contrast forces flat", hc.Tier == VisualTier.Flat);
            VisualProfile rdp = VisualProfile.Resolve(WindowsKind.Win10, 19045, GraphicsPref.Auto, false, true);
            Check("remote session forces flat", rdp.Tier == VisualTier.Flat);

            // ---- firewall rule naming ----
            string path1 = @"C:\Games\Valorant\VALORANT-Win64-Shipping.exe";
            string n1 = Firewall.BlockRuleName(path1);
            Check("rule name stable", n1 == Firewall.BlockRuleName(path1));
            Check("rule name unique per path", n1 != Firewall.BlockRuleName(@"C:\Other\Valorant.exe"));
            Check("rule name tagged", n1.StartsWith("NetGuard Block ", StringComparison.Ordinal));
            Check("rule name has hash", n1.IndexOf('[') > 0 && n1.EndsWith("]", StringComparison.Ordinal));
            Check("basename kept", n1.Contains("VALORANT-Win64-Shipping"));

            // ---- localization ----
            FieldInfo enField = typeof(Loc).GetField("En", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo faField = typeof(Loc).GetField("Fa", BindingFlags.Static | BindingFlags.NonPublic);
            Dictionary<string, string> en = enField.GetValue(null) as Dictionary<string, string>;
            Dictionary<string, string> fa = faField.GetValue(null) as Dictionary<string, string>;
            Check("EN table loaded", en != null && en.Count >= 50);
            Check("FA table loaded", fa != null && fa.Count >= 50);
            if (en != null && fa != null)
            {
                bool sameSets = true;
                foreach (string k in en.Keys) if (!fa.ContainsKey(k)) { sameSets = false; break; }
                foreach (string k in fa.Keys) if (!en.ContainsKey(k)) { sameSets = false; break; }
                Check("EN/FA key parity", sameSets);
                Check("table sizes equal", en.Count == fa.Count);
            }

            Loc.Set(Lang.Fa);
            Check("fa rtl", Loc.IsRtl);
            Check("fa digits", Loc.Num(123) == "\u06F1\u06F2\u06F3");
            Check("fa translate", Loc.T("FilterAll") == "\u0647\u0645\u0647");
            Loc.Set(Lang.En);
            Check("en ltr", !Loc.IsRtl);
            Check("en digits passthrough", Loc.Num(123) == "123");

            // ---- settings bounds ----
            Settings s = new Settings();
            Check("default window sane", s.WindowWidth >= 720 && s.WindowHeight >= 540);

            Console.WriteLine();
            Console.WriteLine("RESULT: {0} passed, {1} failed", _pass, _fail);
            return _fail == 0 ? 0 : 1;
        }
    }
}
