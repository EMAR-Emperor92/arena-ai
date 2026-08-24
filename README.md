<div dir="rtl" align="center">

# 🛡️ نت‌گارد | NetGuard

**اینترنتِ هر بازی یا برنامه را با یک کلید قطع و وصل کنید — روی ویندوز ۷ تا ۱۱**
**Cut or restore the internet of any game or app with one switch — Windows 7, 8, 8.1, 10 & 11**

![os](https://img.shields.io/badge/OS-Windows%207%20%7C%208%20%7C%208.1%20%7C%2010%20%7C%2011-0078D7)
![lang](https://img.shields.io/badge/%D8%B2%D8%A8%D8%A7%D9%86-%D9%81%D8%A7%D8%B1%D8%B3%DB%8C%20%2B%20English-1BA1E2)
![net](https://img.shields.io/badge/target-.NET%20Framework%204.0-8e44ad)

</div>

---

<div dir="rtl">

## ✨ این برنامه چه کاری می‌کند؟

جلوی هر برنامه یا بازیِ نصب‌شده روی سیستم، **یک کلید (سوییچ)** گذاشته می‌شود؛ با یک کلیک:

- ⛔ **قطع اینترنت** آن برنامه (قانون Block ورودی + خروجی در فایروال ویندوز)
- ✅ **وصل مجدد** اینترنت (حذف قانون، کاملاً برگشت‌پذیر)

همه‌چیز از طریق **فایروال خود ویندوز** انجام می‌شود — بدون درایور، بدون سرویس اضافه، بدون تغییر در خود برنامه‌ها.

## 🪟 ظاهرِ تطبیق‌پذیر با هر ویندوز

برنامه نسخهٔ ویندوز را تشخیص می‌دهد (`RtlGetVersion`) و ظاهر و انیمیشن را خودکار تنظیم می‌کند:

| ویندوز | افکت پس‌زمینه | گوشه‌ها | انیمیشن |
|---|---|---|---|
| **7** | شیشهٔ ایروی واقعی (DWM Sheet of Glass) | — | نرم و کلاسیک |
| **8 / 8.1** | مسطح وفادار به سبک مترینو (شیشه در Win8 حذف شد) | تیز | سریع و اسنیپ |
| **10** | اکریلیک / Blur پشت پنجره (`SetWindowCompositionAttribute`) | ۸px | استاندارد |
| **11** | **مایکا** + گوشه گرد + نوار عنوان تاریک (`DwmSetWindowAttribute`) | ۱۲px | کامل |

در حالت `High Contrast`، اتصال `RDP` یا ترجیح «گرافیک کم» → به‌صورت ایمن به حالت مسطح برمی‌گردد.

## 🌐 دوزبانه و راست‌چین

- فارسی 🇮🇷 و English 🇬🇧 با یک کلیک، زنده و بدون ری‌استارت
- چیدمان RTL/LTR خودکار، ارقام فارسی در حالت فارسی
- تشخیص زبان ویندوز در اولین اجرا

## 🚀 ساخت و اجرا

### روش ۱ — بدون نصب هیچ‌چیز (پیشنهادی)
روی هر ویندوز ۷ تا ۱۱ (که NET 4.x. دارد — در ویندوز ۸ به بعد از قبل هست):

```cmd
tools\build.cmd
```

خروجی: `release\NetGuard.exe` — یک فایل تنها، حدود چند صد کیلوبایت.
(کامپایلر C#‎ داخل خود ویندوز استفاده می‌شود؛ نه VS لازم است نه SDK.)

> ویندوز ۷ بدون هیچ NET 4.x.؟ یک‌بار [NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) نصب کنید.

### روش ۲ — با Visual Studio یا dotnet SDK
```
dotnet build src\NetGuard\NetGuard.csproj -c Release
```

### اجرا
دابل‌کلیک روی `NetGuard.exe`؛ هنگام استفاده از کلیدها، خودِ برنامه اجازهٔ مدیر (UAC) می‌خواهد. حالتِ «فقط-نمایش» هم بدون اجازهٔ مدیر کار می‌کند.

## 🔒 امنیت و برگشت‌پذیری

- قانون‌ها با نام `NetGuard Block <app> [<hash>]` و گروه `NetGuard` ساخته می‌شوند — در `wf.msc` کاملاً قابل مشاهده و حذف
- دکمهٔ «وصل کردن همه» همهٔ قانون‌های ساخته‌شدهٔ برنامه را یک‌جا پاک می‌کند
- برنامه هیچ‌وقت فایروال را روشن/خاموش نمی‌کند؛ فقط قانون اضافه/حذف می‌کند
- «کلیک دوباره حین عملیات» مسدود است (قفل دکمه تا پایان عملیات + تأیید مجدد از فایروال)

</div>

---

## 🧪 Tests & verification

```bash
python3 tests/verify_logic.py      # 243 static & logic checks (runs anywhere)
```

Windows CI equivalent: `tests/NetGuard.Tests` (console runner, same matrix).
Live UI design preview: open `preview/index.html` in a browser.

## 📁 Project layout

```
src/NetGuard/            C# WPF application (no XAML -> builds with in-box csc)
  core/                  OS detect, visual profile, DWM, firewall, scanner, i18n, settings
  ui/                    toggle switch, animations, icons, palette, controls
tests/verify_logic.py    243-check verification harness (C#5 rules, i18n parity, logic)
tests/NetGuard.Tests/    C# console test runner for Windows
tools/build.cmd          ZERO-DEPENDENCY build (uses the compiler inside Windows)
tools/build.ps1          optional dotnet/MSBuild build
tools/make_ico.py        pure-python icon builder (no PIL needed)
assets/app.ico           multi-size application icon
preview/index.html       animated, bilingual UI design preview
release/                 build output folder
REVIEW-20-STAGES.md      the full 20-stage engineering & review report (FA+EN)
```

## ⚠️ Notes & limitations

- UWP/Store apps are not listed (their firewall rules work differently) — Win32 apps & games are fully covered
- Mica needs Windows 11 22H2+; on 21H2 NetGuard gracefully falls back to a mica-like tone
- Windows 8 intentionally has no glass (Microsoft removed DWM glass in Win8) — the flat look is authentic

<div dir="rtl" align="center">

**ساخته‌شده با بررسی ۲۰ مرحله‌ای — [گزارش کامل](REVIEW-20-STAGES.md)** ⬅️ جزئیات همهٔ مراحل، باگ‌های رفع‌شده و نتایج تست

</div>
