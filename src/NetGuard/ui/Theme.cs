// ---------------------------------------------------------------------------
// NetGuard - Theme.cs
// Palette engine (Stage 7). Colors adapt to: theme (light/dark), visual tier
// (glass / flat / acrylic / mica) and the system accent color.
// All brushes that are reused are frozen for performance.
// ---------------------------------------------------------------------------

using System;
using System.Windows.Media;
using NetGuard.Core;

namespace NetGuard.Ui
{
    public sealed class Palette
    {
        // surfaces
        public Brush WindowBase;      // used by flat fallback / window tint
        public Brush CardBg;
        public Brush CardHover;
        public Brush CardStroke;
        public Brush ChipBg;
        public Brush ChipFg;

        // text
        public Brush TextMain;
        public Brush TextSub;

        // accents
        public Brush Accent;
        public Brush AccentSoft;
        public Brush Ok;
        public Brush Danger;
        public Brush Warn;

        // pills
        public Brush PillAllowedBg, PillAllowedFg;
        public Brush PillBlockedBg, PillBlockedFg;
        public Brush PillUnknownBg, PillUnknownFg;

        // switch
        public Brush SwitchOn, SwitchOff, SwitchThumb, SwitchDisabledTint;

        // caption
        public Brush CaptionHover;
        public Brush CaptionClose;
        public Brush SearchBg;

        // aurora decoration
        public Brush AuroraA;
        public Brush AuroraB;

        public bool Dark;
    }

    public static class ThemeMgr
    {
        /// <summary>Resolve System theme preference to a concrete mode.</summary>
        public static ThemeMode Resolve(ThemeKind pref)
        {
            if (pref == ThemeKind.Dark) return ThemeMode.Dark;
            if (pref == ThemeKind.Light) return ThemeMode.Light;
            // "System": Windows 10 1809+ has AppsUseLightTheme; older Windows
            // default to light for apps.
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser
                    .OpenReadSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v is int) return ((int)v) == 1 ? ThemeMode.Light : ThemeMode.Dark;
                    }
                }
            }
            catch (Exception) { }
            return ThemeMode.Light;
        }

        public static Palette Build(ThemeMode mode, VisualProfile profile, Color accent)
        {
            bool dark = mode == ThemeMode.Dark;
            Palette p = new Palette();
            p.Dark = dark;

            p.TextMain = Frozen(dark ? Color.FromRgb(0xEC, 0xF1, 0xF8) : Color.FromRgb(0x17, 0x20, 0x2B));
            p.TextSub  = Frozen(dark ? Color.FromRgb(0x9A, 0xA7, 0xB8) : Color.FromRgb(0x5C, 0x6B, 0x7E));

            Color card = dark ? Color.FromArgb((byte)(0xFF * profile.CardAlpha * 0.30), 0xFF, 0xFF, 0xFF)
                              : Color.FromArgb((byte)(0xFF * profile.CardAlpha * 0.90), 0xFF, 0xFF, 0xFF);
            if (profile.Tier == VisualTier.Flat)
            {
                // opaque cards on flat surfaces
                card = dark ? Color.FromRgb(0x1D, 0x25, 0x31) : Color.FromRgb(0xFF, 0xFF, 0xFF);
            }
            p.CardBg = Frozen(card);
            p.CardHover = Frozen(dark ? Color.FromArgb(0x30, 0x7F, 0xA8, 0xD8)
                                      : Color.FromArgb(0x38, 0x33, 0x99, 0xE8));
            p.CardStroke = Frozen(dark ? Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)
                                       : Color.FromArgb(0x22, 0x10, 0x18, 0x28));

            p.ChipBg = Frozen(dark ? Color.FromArgb(0x3D, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x30, 0x00, 0x00, 0x00));
            p.ChipFg = p.TextSub;

            p.Accent = Frozen(accent);
            Color soft = accent; soft.A = (byte)(dark ? 0x46 : 0x3A);
            p.AccentSoft = Frozen(soft);

            p.Ok = Frozen(Color.FromRgb(0x3E, 0xC1, 0x64));
            p.Danger = Frozen(Color.FromRgb(0xE5, 0x48, 0x4D));
            p.Warn = Frozen(Color.FromRgb(0xF5, 0xA6, 0x23));

            p.PillAllowedBg = dark ? Frozen(Color.FromArgb(0x30, 0x3E, 0xC1, 0x64)) : Frozen(Color.FromArgb(0x28, 0x2E, 0x9E, 0x4E));
            p.PillAllowedFg = dark ? Frozen(Color.FromRgb(0x7B, 0xE3, 0x9B)) : Frozen(Color.FromRgb(0x1E, 0x7A, 0x3C));
            p.PillBlockedBg = dark ? Frozen(Color.FromArgb(0x38, 0xE5, 0x48, 0x4D)) : Frozen(Color.FromArgb(0x30, 0xE1, 0x3A, 0x40));
            p.PillBlockedFg = dark ? Frozen(Color.FromRgb(0xFF, 0x9B, 0x9E)) : Frozen(Color.FromRgb(0xB3, 0x24, 0x2A));
            p.PillUnknownBg = p.ChipBg;
            p.PillUnknownFg = p.TextSub;

            p.SwitchOn = Frozen(accent);
            p.SwitchOff = dark ? Frozen(Color.FromRgb(0x3A, 0x44, 0x54)) : Frozen(Color.FromRgb(0xC3, 0xCC, 0xD8));
            p.SwitchThumb = Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF));
            p.SwitchDisabledTint = dark ? Frozen(Color.FromRgb(0x2A, 0x31, 0x3E)) : Frozen(Color.FromRgb(0xE2, 0xE6, 0xEC));

            p.CaptionHover = dark ? Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) : Frozen(Color.FromArgb(0x18, 0x00, 0x00, 0x00));
            p.CaptionClose = Frozen(Color.FromRgb(0xE8, 0x11, 0x23));
            p.SearchBg = dark ? Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) : Frozen(Color.FromArgb(0xF6, 0xF8, 0xFB));

            Color baseColor = Dwm.FlatBackground(dark);
            p.WindowBase = Frozen(baseColor);

            Color auroraA = accent; auroraA.A = 0xFF;
            Color auroraB = Blend(accent, dark ? Color.FromRgb(0x7A, 0x3C, 0xE0) : Color.FromRgb(0x00, 0xD0, 0xB0), 0.5);
            p.AuroraA = Frozen(Color.FromArgb((byte)(0xFF * profile.AuroraOpacity), auroraA.R, auroraA.G, auroraA.B));
            p.AuroraB = Frozen(Color.FromArgb((byte)(0xFF * profile.AuroraOpacity * 0.9), auroraB.R, auroraB.G, auroraB.B));

            return p;
        }

        private static Brush Frozen(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Color Blend(Color a, Color b, double t)
        {
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }
    }
}
