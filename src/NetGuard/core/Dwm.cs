// ---------------------------------------------------------------------------
// NetGuard - Dwm.cs
// Desktop Window Manager interop layer (Stage 6).
//
//   Win7 : DwmExtendFrameIntoClientWindow(-1) -> "sheet of glass" Aero effect
//   Win10: SetWindowCompositionAttribute(ACCENT_ENABLE_BLURBEHIND/ACRYLIC)
//   Win11: DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE = Mica) + rounded
//          corners + immersive dark titlebar
//
// Every call is defensive: on failure the app falls back to the flat tier and
// keeps working (no crash, no "one-click bug").
// ---------------------------------------------------------------------------

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace NetGuard.Core
{
    public static class Dwm
    {
        // ---- attribute ids ----
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;   // 19 on early Win10 builds
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;  // Win11
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;       // Win11 22H2+
        private const int DWMSBT_MAINWINDOW_MICA = 2;
        private const int DWMWCP_ROUND = 2;

        private const uint DWM_SUCCEEDED = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        private enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;   // 0xAABBGGRR
            public int AnimationId;
        }

        private enum WindowCompositionAttribute { WCA_ACCENT_POLICY = 19 }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmIsCompositionEnabled(out bool enabled);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientWindow(IntPtr hwnd, ref MARGINS margins);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetColorizationColor(out uint color, out bool opaqueBlend);

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        private static IntPtr Handle(Window w)
        {
            return new WindowInteropHelper(w).Handle;
        }

        /// <summary>True when DWM composition is on (always true on Win8+).</summary>
        public static bool IsCompositionEnabled()
        {
            try
            {
                bool enabled;
                int hr = DwmIsCompositionEnabled(out enabled);
                return hr == DWM_SUCCEEDED && enabled;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Win7: extend a full sheet of glass behind the window.</summary>
        public static bool EnableSheetOfGlass(Window w)
        {
            try
            {
                IntPtr h = Handle(w);
                if (h == IntPtr.Zero) return false;
                MARGINS m = new MARGINS();
                m.cxLeftWidth = -1; m.cxRightWidth = -1;
                m.cyTopHeight = -1; m.cyBottomHeight = -1;
                return DwmExtendFrameIntoClientWindow(h, ref m) == DWM_SUCCEEDED;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Win10: blur-behind (safe on every Win10 build).</summary>
        public static bool EnableBlurBehind(Window w, Color tint)
        {
            return SetAccent(w, AccentState.ACCENT_ENABLE_BLURBEHIND, tint);
        }

        /// <summary>Win10 17063+/Win11: acrylic with tint color.</summary>
        public static bool EnableAcrylic(Window w, Color tint)
        {
            return SetAccent(w, AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, tint);
        }

        public static bool DisableAccent(Window w)
        {
            return SetAccent(w, AccentState.ACCENT_DISABLED, Colors.Transparent);
        }

        private static bool SetAccent(Window w, AccentState state, Color tint)
        {
            try
            {
                IntPtr h = Handle(w);
                if (h == IntPtr.Zero) return false;

                AccentPolicy policy = new AccentPolicy();
                policy.AccentState = (int)state;
                policy.AccentFlags = 2;   // ACCENT_FLAG_DRAW_ALLBORDERS - keep window edge visible
                policy.GradientColor = (tint.A << 24) | (tint.B << 16) | (tint.G << 8) | tint.R;

                int size = Marshal.SizeOf(typeof(AccentPolicy));
                IntPtr pPolicy = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(policy, pPolicy, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = (int)WindowCompositionAttribute.WCA_ACCENT_POLICY;
                    data.Data = pPolicy;
                    data.SizeOfData = size;
                    return SetWindowCompositionAttribute(h, ref data) != 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(pPolicy);
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>Win11 22H2+: Mica backdrop. Window must NOT be layered (AllowsTransparency=false).</summary>
        public static bool EnableMica(Window w)
        {
            try
            {
                IntPtr h = Handle(w);
                if (h == IntPtr.Zero) return false;
                int val = DWMSBT_MAINWINDOW_MICA;
                return DwmSetWindowAttribute(h, DWMWA_SYSTEMBACKDROP_TYPE, ref val, 4) == DWM_SUCCEEDED;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Win11: ask DWM for rounded window corners.</summary>
        public static bool EnableRoundedCorners(Window w)
        {
            try
            {
                IntPtr h = Handle(w);
                if (h == IntPtr.Zero) return false;
                int val = DWMWCP_ROUND;
                return DwmSetWindowAttribute(h, DWMWA_WINDOW_CORNER_PREFERENCE, ref val, 4) == DWM_SUCCEEDED;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Win10/11: dark (immersive) mode for the system-drawn parts.</summary>
        public static bool TryDarkMode(Window w)
        {
            try
            {
                IntPtr h = Handle(w);
                if (h == IntPtr.Zero) return false;
                int one = 1;
                if (DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, ref one, 4) == DWM_SUCCEEDED) return true;
                return DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE - 1, ref one, 4) == DWM_SUCCEEDED;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Best-effort system accent color. Order: DWM colorization (7/8) ->
        /// AccentPalette registry (10/11) -> per-OS fallback constant.</summary>
        public static Color SystemAccent(OsInfo os)
        {
            // 1) AccentPalette (Windows 10 / 11)
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenReadSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (k != null)
                    {
                        byte[] pal = k.GetValue("AccentPalette") as byte[];
                        if (pal != null && pal.Length >= 4)
                        {
                            // first entry is stored B,G,R,unused
                            byte b = pal[0], g = pal[1], r = pal[2];
                            if (r != 0 || g != 0 || b != 0) return Color.FromRgb(r, g, b);
                        }
                    }
                }
            }
            catch (Exception) { }

            // 2) DWM colorization (Windows 7 / 8 / 8.1)
            try
            {
                uint c; bool opaque;
                if (DwmGetColorizationColor(out c, out opaque) == DWM_SUCCEEDED)
                {
                    byte a = (byte)((c >> 24) & 0xFF);
                    byte r = (byte)((c >> 16) & 0xFF);
                    byte g = (byte)((c >> 8) & 0xFF);
                    byte b = (byte)(c & 0xFF);
                    if (a > 0 && (r + g + b) > 30) return Color.FromRgb(r, g, b);
                }
            }
            catch (Exception) { }

            // 3) DWM AccentColor registry (Windows 8)
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenReadSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AccentColor");
                        if (v is int)
                        {
                            int c = (int)v;
                            byte r = (byte)((c >> 16) & 0xFF);
                            byte g = (byte)((c >> 8) & 0xFF);
                            byte b = (byte)(c & 0xFF);
                            if (r != 0 || g != 0 || b != 0) return Color.FromRgb(r, g, b);
                        }
                    }
                }
            }
            catch (Exception) { }

            // 4) Authentic per-OS defaults
            switch (os.Kind)
            {
                case WindowsKind.Win7: return Color.FromRgb(0x4E, 0x9C, 0xE8);   // Aero blue
                case WindowsKind.Win8:
                case WindowsKind.Win81: return Color.FromRgb(0x1B, 0xA1, 0xE2); // Modern accent
                case WindowsKind.Win10: return Color.FromRgb(0x00, 0x78, 0xD7); // Fluent blue
                default: return Color.FromRgb(0x4C, 0xC2, 0xFF);                // Win11 mica blue
            }
        }

        /// <summary>Tint used behind acrylic/blur: adapts to theme darkness.</summary>
        public static Color AcrylicTint(bool dark)
        {
            return dark ? Color.FromArgb(0xB2, 0x14, 0x1B, 0x22)
                        : Color.FromArgb(0xB2, 0xF3, 0xF5, 0xF9);
        }

        /// <summary>Opaque fallback background when fancy backdrops are unavailable.</summary>
        public static Color FlatBackground(bool dark)
        {
            return dark ? Color.FromRgb(0x14, 0x1A, 0x24) : Color.FromRgb(0xF0, 0xF3, 0xF8);
        }
    }
}
