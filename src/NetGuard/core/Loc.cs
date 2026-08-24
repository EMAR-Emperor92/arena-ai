// ---------------------------------------------------------------------------
// NetGuard - Loc.cs
// Localization engine (Stage 11). Full English + Persian dictionaries with a
// live-switch event, RTL awareness and Persian numeral conversion.
// The verify_logic.py harness cross-checks that EN and FA tables contain
// exactly the same keys - no missing translation can ship.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace NetGuard.Core
{
    public enum Lang { En, Fa }

    public static class Loc
    {
        public static Lang Current = Lang.En;

        /// <summary>Fired after the language changes so every control can re-render.</summary>
        public static event Action LanguageChanged;

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> Fa = new Dictionary<string, string>(StringComparer.Ordinal);

        static Loc()
        {
            #region English
            En["AppName"] = "NetGuard";
            En["Tagline"] = "Cut or restore the internet of any game or app - with one switch";
            En["SearchPlaceholder"] = "Search apps and games...";
            En["FilterAll"] = "All";
            En["FilterGames"] = "Games";
            En["FilterRunning"] = "Running";
            En["FilterBlocked"] = "Blocked";
            En["BtnRefresh"] = "Refresh";
            En["BtnAdd"] = "Add program";
            En["BtnUnblockAll"] = "Unblock all";
            En["StatusAllowed"] = "Internet: ON";
            En["StatusBlocked"] = "Internet: OFF";
            En["StatusPartial"] = "Partially blocked";
            En["StatusUnknown"] = "Unknown";
            En["StatusChecking"] = "Checking...";
            En["BusyScanning"] = "Scanning installed apps and games...";
            En["BusyApplying"] = "Applying firewall rules...";
            En["FirewallOn"] = "Firewall active";
            En["FirewallOff"] = "Firewall is OFF - rules will not protect";
            En["WarnNotAdminTitle"] = "Administrator permission needed";
            En["WarnNotAdminBody"] = "Changing firewall rules requires administrator rights. Restart NetGuard with permission, or keep browsing in view-only mode.";
            En["BtnElevate"] = "Restart with permission";
            En["BtnViewOnly"] = "Continue view-only";
            En["ElevateCancelled"] = "Permission was not granted - staying in view-only mode.";
            En["ViewOnlyMode"] = "VIEW-ONLY MODE - switches disabled";
            En["ToastBlockOk"] = "Internet blocked for:\n{0}";
            En["ToastUnblockOk"] = "Internet restored for:\n{0}";
            En["ToastBlockFail"] = "Could not block:\n{0}";
            En["ToastUnblockFail"] = "Could not restore:\n{0}";
            En["ToastRefreshed"] = "List refreshed";
            En["ToastNoApps"] = "No apps found";
            En["ToastNoResult"] = "Nothing matches your search";
            En["ToastUnblockAllOk"] = "All NetGuard rules removed";
            En["ToastAdded"] = "Added: {0}";
            En["ToastAddExists"] = "That program is already in the list";
            En["GameTag"] = "GAME";
            En["RunningTag"] = "RUNNING";
            En["FooterInfo"] = "{0} apps   |   {1} blocked";
            En["FooterViewOnly"] = "View-only";
            En["WindowsBadge"] = "{0}  |  {1}";   // "Windows 11  |  Mica"
            En["TierGlass"] = "Aero Glass";
            En["TierFlat"] = "Flat";
            En["TierAcrylic"] = "Acrylic";
            En["TierMica"] = "Mica";
            En["ThemeTooltip"] = "Toggle light / dark theme";
            En["LangTooltip"] = "Switch language / تغییر زبان";
            En["Minimize"] = "Minimize";
            En["Maximize"] = "Maximize";
            En["Restore"] = "Restore";
            En["Close"] = "Close";
            En["ConfirmTitle"] = "Please confirm";
            En["ConfirmUnblockAll"] = "Remove every NetGuard rule and restore internet for all programs?";
            En["Yes"] = "Yes";
            En["No"] = "No";
            En["ErrorTitle"] = "Oops!";
            En["UnexpectedError"] = "Something went wrong, but nothing was damaged. Details were saved to the log.";
            En["AlreadyRunning"] = "NetGuard is already running.";
            En["AddDialogTitle"] = "Choose a program (exe)";
            En["SwitchTooltip"] = "Click to cut / restore this program's internet";
            En["LangEn"] = "English";
            En["LangFa"] = "فارسی";
            En["NeedsNetNote"] = "Blocking takes effect immediately for new connections.";
            En["BlockedHint"] = "Blocked";
            En["AllowedHint"] = "Connected";
            #endregion

            #region Persian
            Fa["AppName"] = "نت‌گارد";
            Fa["Tagline"] = "اینترنتِ هر بازی یا برنامه را با یک کلید قطع و وصل کنید";
            Fa["SearchPlaceholder"] = "جست‌وجوی برنامه‌ها و بازی‌ها...";
            Fa["FilterAll"] = "همه";
            Fa["FilterGames"] = "بازی‌ها";
            Fa["FilterRunning"] = "در حال اجرا";
            Fa["FilterBlocked"] = "قطع‌شده";
            Fa["BtnRefresh"] = "بازخوانی";
            Fa["BtnAdd"] = "افزودن برنامه";
            Fa["BtnUnblockAll"] = "وصل کردن همه";
            Fa["StatusAllowed"] = "اینترنت: وصل";
            Fa["StatusBlocked"] = "اینترنت: قطع";
            Fa["StatusPartial"] = "قطعِ ناقص";
            Fa["StatusUnknown"] = "نامشخص";
            Fa["StatusChecking"] = "در حال بررسی...";
            Fa["BusyScanning"] = "در حال پیدا کردن برنامه‌ها و بازی‌ها...";
            Fa["BusyApplying"] = "در حال اعمال قانون فایروال...";
            Fa["FirewallOn"] = "فایروال فعال است";
            Fa["FirewallOff"] = "فایروال خاموش است - قوانین اعمال نمی‌شوند";
            Fa["WarnNotAdminTitle"] = "نیاز به اجازهٔ مدیر";
            Fa["WarnNotAdminBody"] = "برای تغییر قوانین فایروال باید دسترسی مدیر داشته باشید. نت‌گارد را با اجازهٔ مدیر دوباره اجرا کنید یا در حالتِ فقط-نمایش بمانید.";
            Fa["BtnElevate"] = "اجرای دوباره با اجازهٔ مدیر";
            Fa["BtnViewOnly"] = "ادامه در حالت فقط-نمایش";
            Fa["ElevateCancelled"] = "اجازه داده نشد - در حالت فقط-نمایش می‌مانیم.";
            Fa["ViewOnlyMode"] = "حالت فقط-نمایش - کلیدها غیرفعال‌اند";
            Fa["ToastBlockOk"] = "اینترنت این برنامه قطع شد:\n{0}";
            Fa["ToastUnblockOk"] = "اینترنت این برنامه وصل شد:\n{0}";
            Fa["ToastBlockFail"] = "قطع اینترنت ممکن نشد:\n{0}";
            Fa["ToastUnblockFail"] = "وصل کردن اینترنت ممکن نشد:\n{0}";
            Fa["ToastRefreshed"] = "فهرست به‌روز شد";
            Fa["ToastNoApps"] = "هیچ برنامه‌ای پیدا نشد";
            Fa["ToastNoResult"] = "موردی مطابق جست‌وجو پیدا نشد";
            Fa["ToastUnblockAllOk"] = "همهٔ قانون‌های نت‌گارد حذف شد";
            Fa["ToastAdded"] = "اضافه شد: {0}";
            Fa["ToastAddExists"] = "این برنامه از قبل در فهرست هست";
            Fa["GameTag"] = "بازی";
            Fa["RunningTag"] = "در حال اجرا";
            Fa["FooterInfo"] = "{0} برنامه   |   {1} قطع‌شده";
            Fa["FooterViewOnly"] = "فقط-نمایش";
            Fa["WindowsBadge"] = "{0}  |  {1}";
            Fa["TierGlass"] = "شیشهٔ ایرو";
            Fa["TierFlat"] = "مسطح";
            Fa["TierAcrylic"] = "اکریلیک";
            Fa["TierMica"] = "مایکا";
            Fa["ThemeTooltip"] = "تغییر پوستهٔ روشن / تاریک";
            Fa["LangTooltip"] = "Switch language / تغییر زبان";
            Fa["Minimize"] = "کمینه";
            Fa["Maximize"] = "بیشینه";
            Fa["Restore"] = "بازگردانی";
            Fa["Close"] = "بستن";
            Fa["ConfirmTitle"] = "لطفاً تأیید کنید";
            Fa["ConfirmUnblockAll"] = "همهٔ قانون‌های نت‌گارد حذف شود و اینترنت همهٔ برنامه‌ها وصل شود؟";
            Fa["Yes"] = "بله";
            Fa["No"] = "خیر";
            Fa["ErrorTitle"] = "اوپس!";
            Fa["UnexpectedError"] = "مشکلی پیش آمد اما چیزی خراب نشد. جزئیات در فایل گزارش ذخیره شد.";
            Fa["AlreadyRunning"] = "نت‌گارد از قبل در حال اجراست.";
            Fa["AddDialogTitle"] = "انتخاب یک برنامه (exe)";
            Fa["SwitchTooltip"] = "برای قطع یا وصل شدن اینترنتِ این برنامه کلیک کنید";
            Fa["LangEn"] = "English";
            Fa["LangFa"] = "فارسی";
            Fa["NeedsNetNote"] = "قطعِ اینترنت بلافاصله روی اتصال‌های جدید اعمال می‌شود.";
            Fa["BlockedHint"] = "قطع";
            Fa["AllowedHint"] = "وصل";
            #endregion
        }

        /// <summary>Translate a key with optional format args.</summary>
        public static string T(string key, params object[] args)
        {
            string value;
            Dictionary<string, string> table = (Current == Lang.Fa) ? Fa : En;
            if (!table.TryGetValue(key, out value)) value = key;
            if (args != null && args.Length > 0)
            {
                try { value = string.Format(CultureInfo.CurrentCulture, value, args); }
                catch (Exception) { }
            }
            return value;
        }

        public static bool IsRtl
        {
            get { return Current == Lang.Fa; }
        }

        public static void Set(Lang lang)
        {
            if (Current == lang) return;
            Current = lang;
            try
            {
                CultureInfo ci = (lang == Lang.Fa)
                    ? CultureInfo.CreateSpecificCulture("fa-IR")
                    : CultureInfo.CreateSpecificCulture("en-US");
                Thread.CurrentThread.CurrentUICulture = ci;
                Thread.CurrentThread.CurrentCulture = ci;
            }
            catch (Exception) { }
            Action handlers = LanguageChanged;
            if (handlers != null) handlers();
        }

        /// <summary>Pick the startup language from the OS UI culture.</summary>
        public static Lang DetectDefault()
        {
            try
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                if (string.Equals(iso, "fa", StringComparison.OrdinalIgnoreCase)) return Lang.Fa;
            }
            catch (Exception) { }
            return Lang.En;
        }

        private static readonly char[] FaDigits = new char[] { '۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹' };

        /// <summary>Convert ASCII digits to Persian digits when UI language is Fa.</summary>
        public static string Num(object number)
        {
            string s = (number == null) ? "" : number.ToString();
            if (Current != Lang.Fa || s.Length == 0) return s;
            char[] chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c >= '0' && c <= '9') chars[i] = FaDigits[c - '0'];
            }
            return new string(chars);
        }
    }
}
