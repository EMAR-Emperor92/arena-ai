// ---------------------------------------------------------------------------
// NetGuard - OsInfo.cs
// Windows version detection engine (Stage 4 of the 20-stage engineering pass).
//
// Detection strategy (most reliable first):
//   1) RtlGetVersion (ntdll)  - never lies, works on Vista..Win11, no manifest
//      needed (unlike Environment.OSVersion / GetVersionEx which lie on 8.1+).
//   2) Registry CurrentVersion (CurrentMajorVersionNumber / CurrentBuildNumber)
//      - available on Win10/11 only, used as a cross-check.
//   3) Environment.OSVersion  - last resort fallback.
//
// The classifier itself is pure logic (unit-testable without Windows):
//      OsInfo.Classify(6, 1, 7601) == WindowsKind.Win7   etc.
// ---------------------------------------------------------------------------

using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NetGuard.Core
{
    /// <summary>Windows edition the app is running on.</summary>
    public enum WindowsKind
    {
        Older,   // Vista or earlier  -> conservative visuals
        Win7,    // 6.1  -> Aero Glass
        Win8,    // 6.2  -> flat / modern accent
        Win81,   // 6.3  -> flat / modern accent
        Win10,   // 10.0 build < 22000 -> Acrylic / blur
        Win11,   // 10.0 build >= 22000 -> Mica + rounded corners
        Unknown
    }

    public sealed class OsInfo
    {
        public WindowsKind Kind { get; private set; }
        public int Major { get; private set; }
        public int Minor { get; private set; }
        public int Build { get; private set; }
        public string Csd { get; private set; }   // service pack string ("Service Pack 1")

        private OsInfo() { }

        // ---------------- pure classifier (unit tested) ----------------
        public static WindowsKind Classify(int major, int minor, int build)
        {
            if (major > 10) return WindowsKind.Win11;              // future-proof
            if (major == 10)
            {
                if (build >= 22000) return WindowsKind.Win11;
                return WindowsKind.Win10;
            }
            if (major == 6)
            {
                switch (minor)
                {
                    case 0: return WindowsKind.Older;              // Vista
                    case 1: return WindowsKind.Win7;
                    case 2: return WindowsKind.Win8;
                    case 3: return WindowsKind.Win81;
                    default: return WindowsKind.Older;             // 2003 / XP-64
                }
            }
            if (major < 6) return WindowsKind.Older;
            return WindowsKind.Unknown;
        }

        /// <summary>True when this Windows can render DWM glass (Vista/7 with composition).</summary>
        public static bool SupportsAeroGlass(WindowsKind kind)
        {
            return kind == WindowsKind.Win7 || kind == WindowsKind.Older;
        }

        /// <summary>True when SetWindowCompositionAttribute accent effects exist (Win10 builds).</summary>
        public static bool SupportsAcrylic(WindowsKind kind, int build)
        {
            if (kind == WindowsKind.Win10 || kind == WindowsKind.Win11) return true;
            return false;
        }

        /// <summary>Mica backdrop attribute (DWMWA_SYSTEMBACKDROP_TYPE) exists on 22H2+ (build 22621).</summary>
        public static bool SupportsMica(WindowsKind kind, int build)
        {
            return (kind == WindowsKind.Win11) && build >= 22621;
        }

        /// <summary>Rounded-corner attribute exists on every Win11 build.</summary>
        public static bool SupportsRoundedCorners(WindowsKind kind)
        {
            return kind == WindowsKind.Win11;
        }

        // ---------------- runtime detection ----------------
        public static OsInfo Detect()
        {
            int major = 0, minor = 0, build = 0;
            string csd = "";
            if (TryRtlGetVersion(ref major, ref minor, ref build, ref csd)) { }
            else if (TryRegistry(ref major, ref minor, ref build)) { }
            else
            {
                Version v = Environment.OSVersion.Version;
                major = v.Major; minor = v.Minor; build = v.Build;
            }
            WindowsKind kind = Classify(major, minor, build);
            if (kind == WindowsKind.Unknown) kind = WindowsKind.Older; // never blow up downstream
            OsInfo info = new OsInfo();
            info.Major = major; info.Minor = minor; info.Build = build;
            info.Kind = kind; info.Csd = csd == null ? "" : csd;
            return info;
        }

        private static bool TryRtlGetVersion(ref int major, ref int minor, ref int build, ref string csd)
        {
            try
            {
                Native.OSVERSIONINFOEX vi = new Native.OSVERSIONINFOEX();
                vi.dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(Native.OSVERSIONINFOEX));
                int hr = Native.RtlGetVersion(ref vi);
                if (hr != 0) return false;
                major = (int)vi.dwMajorVersion;
                minor = (int)vi.dwMinorVersion;
                build = (int)vi.dwBuildNumber;
                csd = vi.szCSDVersion;
                return major > 0;
            }
            catch (Exception) { return false; }
        }

        private static bool TryRegistry(ref int major, ref int minor, ref int build)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenReadSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k == null) return false;
                    object mj = k.GetValue("CurrentMajorVersionNumber");
                    object mn = k.GetValue("CurrentMinorVersionNumber");
                    object bl = k.GetValue("CurrentBuildNumber");
                    if (mj is int && mn is int)
                    {
                        major = (int)mj; minor = (int)mn;
                        int b;
                        if (bl != null && int.TryParse(bl.ToString(), out b)) build = b;
                        return true;
                    }
                    return false;
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>"Windows 11 Pro (22631)" style description for the header badge.</summary>
        public string ProductName()
        {
            switch (Kind)
            {
                case WindowsKind.Win7: return "Windows 7";
                case WindowsKind.Win8: return "Windows 8";
                case WindowsKind.Win81: return "Windows 8.1";
                case WindowsKind.Win10: return "Windows 10";
                case WindowsKind.Win11: return "Windows 11";
                default: return "Windows";
            }
        }

        public string Edition()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenReadSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        object ed = k.GetValue("EditionID");
                        if (ed != null) return ed.ToString();
                    }
                }
            }
            catch (Exception) { }
            return "";
        }

        private static class Native
        {
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            public struct OSVERSIONINFOEX
            {
                public uint dwOSVersionInfoSize;
                public uint dwMajorVersion;
                public uint dwMinorVersion;
                public uint dwBuildNumber;
                public uint dwPlatformId;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
                public string szCSDVersion;
                public ushort wServicePackMajor;
                public ushort wServicePackMinor;
                public ushort wSuiteMask;
                public byte wProductType;
                public byte wReserved;
            }

            [DllImport("ntdll.dll")]
            public static extern int RtlGetVersion(ref OSVERSIONINFOEX versionInfo);
        }
    }
}
