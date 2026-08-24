// ---------------------------------------------------------------------------
// NetGuard - VisualProfile.cs
// Adaptive visual tier engine (Stage 5).
//
// Every Windows release gets a different "graphics budget":
//   Win7        -> real DWM Aero Glass (sheet of glass) + soft animations
//   Win8 / 8.1  -> flat modern surface (authentic - Microsoft removed glass)
//   Win10       -> Acrylic / blur-behind window composition + animations
//   Win11       -> Mica backdrop + rounded corners + full animation set
// The user can force Low graphics (maximum compatibility) or High.
//
// Pure mapping logic lives in VisualProfile.Resolve(...) so it is unit tested
// the same way it runs.
// ---------------------------------------------------------------------------

using System;
using NetGuard.Core;

namespace NetGuard.Core
{
    public enum VisualTier
    {
        Flat,      // opaque gradient, minimal effects
        Glass,     // Win7 DWM glass
        Acrylic,   // Win10 blur/acrylic composition
        Mica       // Win11 mica backdrop
    }

    public enum GraphicsPref { Auto, Low, High }
    public enum ThemeKind { Light, Dark, System }
    public enum ThemeMode { Light, Dark }

    public sealed class VisualProfile
    {
        public VisualTier Tier { get; private set; }
        public WindowsKind Os { get; private set; }
        public int Build { get; private set; }

        /// <summary>Corner radius of cards (px). Rounded-corner era starts with Win10 style.</summary>
        public int CardRadius { get; private set; }

        /// <summary>Base duration multiplier for animations (1.0 = normal).</summary>
        public double AnimScale { get; private set; }

        /// <summary>Opacity of floating "aurora" decoration (0 = disabled).</summary>
        public double AuroraOpacity { get; private set; }

        /// <summary>Use per-pixel DropShadowEffects (costly on old GPUs).</summary>
        public bool AllowShadows { get; private set; }

        /// <summary>Window entrance/exit animation duration in ms.</summary>
        public int WindowAnimMs { get; private set; }

        /// <summary>Stagger delay between list rows (ms).</summary>
        public int RowStaggerMs { get; private set; }

        /// <summary>Card background alpha over the backdrop (0..1).</summary>
        public double CardAlpha { get; private set; }

        public static VisualProfile Resolve(WindowsKind os, int build, GraphicsPref pref, bool highContrast, bool remoteSession)
        {
            VisualTier tier;
            int cardRadius;
            double animScale;
            double aurora;
            bool shadows;

            switch (os)
            {
                case WindowsKind.Win7:
                case WindowsKind.Older:
                    tier = VisualTier.Glass;
                    cardRadius = 4;
                    animScale = 1.0;
                    aurora = 0.10;
                    shadows = false;               // Win7 GPUs: keep it light
                    break;

                case WindowsKind.Win8:
                case WindowsKind.Win81:
                    tier = VisualTier.Flat;        // authentic Win8 flat design
                    cardRadius = 0;
                    animScale = 0.8;               // snappy metro-style motion
                    aurora = 0.0;
                    shadows = false;
                    break;

                case WindowsKind.Win10:
                    tier = VisualTier.Acrylic;
                    cardRadius = 8;
                    animScale = 1.0;
                    aurora = 0.14;
                    shadows = true;
                    break;

                case WindowsKind.Win11:
                default:
                    tier = VisualTier.Mica;
                    cardRadius = 12;
                    animScale = 1.0;
                    aurora = 0.16;
                    shadows = true;
                    break;
            }

            // Accessibility / remote desktop forces the safest tier.
            if (highContrast || remoteSession)
            {
                tier = VisualTier.Flat;
                aurora = 0.0;
                shadows = false;
            }

            if (pref == GraphicsPref.Low)
            {
                tier = VisualTier.Flat;
                aurora = 0.0;
                shadows = false;
            }
            else if (pref == GraphicsPref.High)
            {
                shadows = true;
                if (aurora < 0.12 && !highContrast && !remoteSession) aurora = 0.12;
            }

            VisualProfile p = new VisualProfile();
            p.Os = os;
            p.Build = build;
            p.Tier = tier;
            p.CardRadius = cardRadius;
            p.AnimScale = animScale;
            p.AuroraOpacity = aurora;
            p.AllowShadows = shadows;
            p.WindowAnimMs = Clamp((int)(240 * animScale), 120, 400);
            p.RowStaggerMs = Clamp((int)(18 * animScale), 8, 40);
            p.CardAlpha = (tier == VisualTier.Flat) ? 1.0 : 0.72;
            return p;
        }

        /// <summary>Localized tier label key ("Aero Glass", "Acrylic", ...).</summary>
        public string TierLabelKey()
        {
            switch (Tier)
            {
                case VisualTier.Glass: return "TierGlass";
                case VisualTier.Acrylic: return "TierAcrylic";
                case VisualTier.Mica: return "TierMica";
                default: return "TierFlat";
            }
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
