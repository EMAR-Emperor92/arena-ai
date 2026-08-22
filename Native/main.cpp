// کانکت وایفای (Connect Wifi) — native Win32 application (no .NET, no console).
// High-performance edition: parallel multi-source scanning, virtualized (owner-data)
// list view, bounded icon cache, on-disk scan cache, smart RAM usage and a
// signed offline license system (HMAC-SHA256).

#define WINVER 0x0A00
#define _WIN32_WINNT 0x0A00
#define NTDDI_VERSION 0x0A000003
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS

#include <windows.h>
#include <commctrl.h>
#include <shellapi.h>
#include <shlobj.h>
#include <winreg.h>
#include <objbase.h>
#include <oleauto.h>
#include <commdlg.h>

#include <string>
#include <vector>
#include <set>
#include <algorithm>
#include <cwctype>
#include <cstdio>
#include <cmath>
#include <climits>

#include "license_common.h"

// ---------------------------------------------------------------------------
// AppInfo
// ---------------------------------------------------------------------------
struct AppInfo
{
    std::wstring name, nameLower, publisher, version, installLocation, exePath, source;
    bool isGame = false;
    bool blocked = false;
    HICON hIcon = nullptr;
    int iconIndex = -1;
};

// ---------------------------------------------------------------------------
// IDs & constants
// ---------------------------------------------------------------------------
enum {
    IDC_REFRESH = 100,
    IDC_LICENSE = 118,
    IDC_TAB_GAMES = 101,
    IDC_TAB_PROGRAMS = 102,
    IDC_SEARCH = 103,
    IDC_LIST = 104,
    IDC_TOGGLE = 105,
    IDC_BTN_OPEN = 106,
    IDC_BTN_CHOOSE = 107,
    IDC_APPICON = 108,
    IDC_NAME = 109,
    IDC_META = 110,
    IDC_STATE = 111,
    IDC_STATUS = 112,
    IDC_LOGO = 113,
    IDC_TITLE = 114,
    IDC_SUBTITLE = 115,
    // license dialog
    IDC_LIC_EDIT = 120,
    IDC_LIC_OK = 121,
    IDC_LIC_SKIP = 122,
    IDC_LIC_MSG = 123,
};

#define WM_APP_SCAN_DONE (WM_APP + 1)
#define WM_APP_SHOW_LICENSE (WM_APP + 2)

#define MAIN_CLASS   L"ConnectWifiMainWnd"
#define PILL_CLASS   L"ConnectWifiPillTab"
#define TOGGLE_CLASS L"ConnectWifiToggle"
#define LIC_CLASS    L"ConnectWifiLicDlg"

// ---------------------------------------------------------------------------
// Globals
// ---------------------------------------------------------------------------
static HINSTANCE g_hInst;
static int g_dpi = 96;

static COLORREF C_BG      = RGB(0x0E, 0x15, 0x22);
static COLORREF C_PANEL   = RGB(0x12, 0x1B, 0x2A);
static COLORREF C_CARD    = RGB(0x18, 0x22, 0x34);
static COLORREF C_CARDHOV = RGB(0x1E, 0x2B, 0x42);
static COLORREF C_ACCENT  = RGB(0x22, 0xC5, 0x5E);
static COLORREF C_DANGER  = RGB(0xEF, 0x44, 0x44);
static COLORREF C_TEXT    = RGB(0xE7, 0xEC, 0xF5);
static COLORREF C_SECOND  = RGB(0x8B, 0x97, 0xAB);
static COLORREF C_BORDER  = RGB(0x25, 0x30, 0x47);

static HFONT g_fTitle = nullptr, g_fSub = nullptr, g_fBody = nullptr, g_fTab = nullptr, g_fSmall = nullptr;
static HBRUSH g_bBg = nullptr, g_bPanel = nullptr, g_bCard = nullptr;
static HIMAGELIST g_il = nullptr;

static HWND g_main, g_list, g_search, g_toggle, g_refresh, g_licBtn;
static HWND g_icon, g_name, g_meta, g_state, g_status;
static HWND g_tabGames, g_tabPrograms, g_btnOpen, g_btnChoose;
static HWND g_logo, g_title, g_subtitle;
static RECT g_panelRect;

static int g_cat = 0;
static int g_selectedRow = -1;
static int g_selectedApp = -1;
static bool g_scanning = false;
static bool g_eval = true; // evaluation mode until a valid license is present

static std::vector<AppInfo> g_apps;
static std::vector<int> g_view; // indexes into g_apps, filtered + sorted

static lic::LicenseInfo g_license;

// ---------------------------------------------------------------------------
// AppInfo + small utilities
// ---------------------------------------------------------------------------
static int S(int v) { return MulDiv(v, g_dpi, 96); }

static std::wstring wlower(std::wstring s)
{
    for (auto& c : s) c = (wchar_t)towlower(c);
    return s;
}

static std::wstring wtrim(const std::wstring& s)
{
    size_t a = s.find_first_not_of(L" \t\r\n");
    size_t b = s.find_last_not_of(L" \t\r\n");
    if (a == std::wstring::npos) return L"";
    return s.substr(a, b - a + 1);
}

static bool wcontains(const std::wstring& hay, const std::wstring& needle)
{
    return hay.find(needle) != std::wstring::npos;
}

static std::wstring ExpandEnv(const std::wstring& in)
{
    DWORD need = ExpandEnvironmentStringsW(in.c_str(), nullptr, 0);
    if (!need) return in;
    std::vector<wchar_t> buf(need + 1);
    ExpandEnvironmentStringsW(in.c_str(), buf.data(), need + 1);
    return buf.data();
}

static std::wstring GetEditText(HWND h)
{
    int len = GetWindowTextLengthW(h);
    if (len <= 0) return L"";
    std::wstring s(len, L'\0');
    GetWindowTextW(h, &s[0], len + 1);
    return s;
}

static std::wstring RuleName(const std::wstring& exe)
{
    unsigned long long h = 1469598103934665603ULL;
    for (wchar_t c : wlower(exe))
    {
        h ^= (unsigned long long)c; h *= 1099511628211ULL;
        h ^= (unsigned long long)(c >> 8); h *= 1099511628211ULL;
    }
    wchar_t buf[20];
    wsprintfW(buf, L"%016llX", h);
    return L"CW_" + std::wstring(buf);
}

static int Msg(HWND h, const std::wstring& text, const std::wstring& title, UINT flags)
{
    return MessageBoxW(h, text.c_str(), title.c_str(), flags | MB_RTLREADING | MB_RIGHT);
}

// ---------------------------------------------------------------------------
// Logging (lightweight diagnostics)
// ---------------------------------------------------------------------------
static std::wstring GetDataDir()
{
    wchar_t buf[MAX_PATH];
    if (SUCCEEDED(SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, buf)))
        return std::wstring(buf) + L"\\ConnectWifi";
    return L"";
}

static void AppendUtf8File(const std::wstring& path, const std::wstring& text)
{
    HANDLE h = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    std::string u8 = lic::WideToUtf8(text);
    DWORD w = 0;
    WriteFile(h, u8.data(), (DWORD)u8.size(), &w, nullptr);
    CloseHandle(h);
}

static void LogLine(const std::wstring& line)
{
    std::wstring dir = GetDataDir();
    if (dir.empty()) return;
    CreateDirectoryW(dir.c_str(), nullptr);
    SYSTEMTIME st; GetLocalTime(&st);
    wchar_t buf[512];
    wsprintfW(buf, L"[%04d-%02d-%02d %02d:%02d:%02d] %s\n",
              st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond, line.c_str());
    AppendUtf8File(dir + L"\\log.txt", buf);
}

// ---------------------------------------------------------------------------
// Registry / filesystem readers (dynamic buffers)
// ---------------------------------------------------------------------------
static std::wstring ReadValueStr(HKEY k, const wchar_t* name)
{
    DWORD type = 0, size = 0;
    if (RegQueryValueExW(k, name, nullptr, &type, nullptr, &size) != ERROR_SUCCESS) return L"";
    if (type != REG_SZ && type != REG_EXPAND_SZ) return L"";
    if (size == 0) return L"";
    std::vector<wchar_t> buf(size / 2 + 2);
    if (RegQueryValueExW(k, name, nullptr, nullptr, (LPBYTE)buf.data(), &size) != ERROR_SUCCESS) return L"";
    std::wstring v(buf.data());
    if (type == REG_EXPAND_SZ) v = ExpandEnv(v);
    return wtrim(v);
}

static DWORD ReadValueDword(HKEY k, const wchar_t* name)
{
    DWORD v = 0, sz = sizeof(v);
    RegQueryValueExW(k, name, nullptr, nullptr, (LPBYTE)&v, &sz);
    return v;
}

static std::wstring RegReadStr(HKEY root, const wchar_t* sub, const wchar_t* val)
{
    HKEY k;
    if (RegOpenKeyExW(root, sub, 0, KEY_READ, &k) != ERROR_SUCCESS) return L"";
    std::wstring r = ReadValueStr(k, val);
    RegCloseKey(k);
    return r;
}

static std::wstring ReadFileUtf8(const std::wstring& path)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                           OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return L"";
    DWORD sz = GetFileSize(h, nullptr);
    if (sz == 0 || sz == INVALID_FILE_SIZE || sz > (64u << 20)) { CloseHandle(h); return L""; }
    std::vector<char> buf(sz);
    DWORD read = 0;
    if (!ReadFile(h, buf.data(), sz, &read, nullptr) || read == 0) { CloseHandle(h); return L""; }
    CloseHandle(h);
    int len = MultiByteToWideChar(CP_UTF8, 0, buf.data(), (int)read, nullptr, 0);
    if (len <= 0) return L"";
    std::wstring out(len, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, buf.data(), (int)read, &out[0], len);
    return out;
}

static std::wstring VdfGet(const std::wstring& text, const std::wstring& key)
{
    std::wstring pat = L"\"" + key + L"\"";
    size_t pos = text.find(pat);
    if (pos == std::wstring::npos) return L"";
    size_t q = text.find(L'"', pos + pat.size());
    if (q == std::wstring::npos) return L"";
    size_t q2 = text.find(L'"', q + 1);
    if (q2 == std::wstring::npos) return L"";
    return text.substr(q + 1, q2 - q - 1);
}

static std::wstring JsonGet(const std::wstring& text, const std::wstring& key)
{
    std::wstring pat = L"\"" + key + L"\"";
    size_t pos = text.find(pat);
    if (pos == std::wstring::npos) return L"";
    size_t colon = text.find(L':', pos + pat.size());
    if (colon == std::wstring::npos) return L"";
    size_t q = text.find(L'"', colon + 1);
    if (q == std::wstring::npos) return L"";
    size_t q2 = text.find(L'"', q + 1);
    if (q2 == std::wstring::npos) return L"";
    return text.substr(q + 1, q2 - q - 1);
}

static std::wstring ParseDisplayIcon(const std::wstring& icon)
{
    std::wstring s = wtrim(icon);
    if (s.empty()) return L"";
    if (s[0] == L'"')
    {
        size_t e = s.find(L'"', 1);
        if (e != std::wstring::npos) return ExpandEnv(s.substr(1, e - 1));
    }
    size_t comma = s.find(L',');
    return ExpandEnv(comma == std::wstring::npos ? s : s.substr(0, comma));
}

// ---------------------------------------------------------------------------
// Exe finder (bounded recursion + junk folder filtering)
// ---------------------------------------------------------------------------
static const wchar_t* const kJunkDirs[] = {
    L"redist", L"_commonredist", L"commonredist", L"vcredist", L"dxredist", L"directx",
    L"redistributables", L"uninstall", L"uninstaller", L"__installer", L"installer",
    L"setup", L"crashreporter", L"crashhandler", L"dotnet", L"temp", L"tmp", L"logs",
    L"locale", L"locales", L"plugins", L"driver", L"drivers"
};
static const wchar_t* const kJunkNames[] = {
    L"unins000", L"uninstall", L"setup", L"vcredist", L"dxsetup", L"crashpad_handler",
    L"crashreport", L"crashhandler", L"werfault", L"installer", L"uninstaller", L"redist"
};

static bool IsJunkName(const std::wstring& base)
{
    for (const wchar_t* j : kJunkNames)
        if (base.find(j) != std::wstring::npos) return true;
    return false;
}

static int ExeScore(const std::wstring& path, const std::wstring& appNameLower)
{
    size_t slash = path.find_last_of(L'\\');
    std::wstring base = slash == std::wstring::npos ? path : path.substr(slash + 1);
    size_t dot = base.find_last_of(L'.');
    if (dot != std::wstring::npos) base = base.substr(0, dot);
    base = wlower(base);

    int score = 0;
    if (base == appNameLower) score += 1000;
    else if (wcontains(base, appNameLower)) score += 300;
    else if (appNameLower.size() >= 3 && wcontains(appNameLower, base)) score += 200;
    else score += 50;

    std::wstring pl = wlower(path);
    if (pl.find(L"\\bin\\") != std::wstring::npos || pl.find(L"\\bin64\\") != std::wstring::npos) score += 20;
    if (IsJunkName(base)) score -= 500;
    if (pl.find(L"steamapps") != std::wstring::npos) score += 10;
    return score;
}

static std::wstring FindMainExe(const std::wstring& dir, const std::wstring& appName)
{
    if (dir.empty() || GetFileAttributesW(dir.c_str()) == INVALID_FILE_ATTRIBUTES) return L"";
    std::wstring key = wlower(appName);

    std::vector<std::wstring> candidates;
    std::vector<std::wstring> stack = { dir };
    int visitedDirs = 0;

    while (!stack.empty() && visitedDirs < 220 && (int)candidates.size() < 600)
    {
        std::wstring cur = stack.back();
        stack.pop_back();
        visitedDirs++;

        std::wstring pattern = cur + L"\\*.exe";
        WIN32_FIND_DATAW fd;
        HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
        if (h != INVALID_HANDLE_VALUE)
        {
            do {
                if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY))
                    candidates.push_back(cur + L"\\" + fd.cFileName);
            } while (FindNextFileW(h, &fd));
            FindClose(h);
        }

        std::wstring subPattern = cur + L"\\*";
        HANDLE hd = FindFirstFileW(subPattern.c_str(), &fd);
        if (hd != INVALID_HANDLE_VALUE)
        {
            do {
                if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) continue;
                if (!wcscmp(fd.cFileName, L".") || !wcscmp(fd.cFileName, L"..")) continue;
                std::wstring low = wlower(fd.cFileName);
                bool junk = false;
                for (const wchar_t* j : kJunkDirs)
                    if (low == j) { junk = true; break; }
                if (!junk) stack.push_back(cur + L"\\" + fd.cFileName);
            } while (FindNextFileW(hd, &fd));
            FindClose(hd);
        }
    }

    if (candidates.empty()) return L"";
    if (candidates.size() == 1) return candidates[0];

    std::wstring best = candidates[0];
    int bestScore = INT_MIN;
    for (const auto& c : candidates)
    {
        int sc = ExeScore(c, key);
        if (sc > bestScore) { bestScore = sc; best = c; }
    }
    return best;
}

// ---------------------------------------------------------------------------
// Game classification
// ---------------------------------------------------------------------------
static const wchar_t* const kGamePublishers[] = {
    L"valve", L"steam", L"epic games", L"ubisoft", L"electronic arts", L"ea sports",
    L"activision", L"blizzard", L"bethesda", L"rockstar", L"take-two", L"2k", L"square enix",
    L"capcom", L"sega", L"bandai namco", L"konami", L"koei tecmo", L"cd projekt", L"cdprojekt",
    L"paradox", L"wargaming", L"riot games", L"mojang", L"xbox game studios", L"microsoft studios",
    L"gog.com", L"gog", L"devolver", L"team17", L"focus", L"thq", L"gearbox", L"bungie",
    L"505 games", L"warner bros. games", L"warner brothers", L"nintendo", L"ncsoft", L"nexon",
    L"grinding gear", L"larian", L"fromsoftware", L"hi-rez", L"my.com", L"gameloft"
};

static bool LooksLikeGame(const AppInfo& a)
{
    std::wstring pub = wlower(a.publisher);
    for (const wchar_t* p : kGamePublishers)
        if (wcontains(pub, p)) return true;
    std::wstring path = wlower(a.exePath.empty() ? a.installLocation : a.exePath);
    if (wcontains(path, L"steamapps\\common")) return true;
    if (wcontains(path, L"epic games")) return true;
    if (wcontains(path, L"\\games\\")) return true;
    if (wcontains(path, L"ubisoft")) return true;
    return false;
}

// ---------------------------------------------------------------------------
// Scanners (each returns its own vector; safe to run in parallel threads)
// ---------------------------------------------------------------------------
static std::vector<AppInfo> ScanUninstall(HKEY root, const wchar_t* sub)
{
    std::vector<AppInfo> apps;
    HKEY base;
    if (RegOpenKeyExW(root, sub, 0, KEY_READ, &base) != ERROR_SUCCESS) return apps;

    DWORD idx = 0;
    wchar_t keyName[512];
    for (;;)
    {
        DWORD len = 512;
        if (RegEnumKeyExW(base, idx++, keyName, &len, nullptr, nullptr, nullptr, nullptr) != ERROR_SUCCESS)
            break;

        HKEY k;
        if (RegOpenKeyExW(base, keyName, 0, KEY_READ, &k) == ERROR_SUCCESS)
        {
            AppInfo a;
            a.name = ReadValueStr(k, L"DisplayName");
            if (!a.name.empty() && ReadValueDword(k, L"SystemComponent") == 0 &&
                ReadValueStr(k, L"ParentKeyName").empty())
            {
                a.publisher = ReadValueStr(k, L"Publisher");
                a.version = ReadValueStr(k, L"DisplayVersion");
                a.installLocation = ReadValueStr(k, L"InstallLocation");
                a.exePath = ParseDisplayIcon(ReadValueStr(k, L"DisplayIcon"));
                if (a.exePath.empty())
                {
                    // try UninstallString / QuietUninstallString
                    std::wstring us = ReadValueStr(k, L"UninstallString");
                    a.exePath = ParseDisplayIcon(us);
                }
                a.source = L"رجیستری";
                a.isGame = false;
                a.nameLower = wlower(a.name);
                apps.push_back(std::move(a));
            }
            RegCloseKey(k);
        }
    }
    RegCloseKey(base);
    return apps;
}

static std::wstring ResolveLnk(const std::wstring& path)
{
    IShellLinkW* psl = nullptr;
    if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER,
                                IID_IShellLinkW, (void**)&psl))) return L"";
    IPersistFile* pf = nullptr;
    std::wstring out;
    if (SUCCEEDED(psl->QueryInterface(IID_IPersistFile, (void**)&pf)))
    {
        if (SUCCEEDED(pf->Load(path.c_str(), STGM_READ)))
        {
            wchar_t target[MAX_PATH];
            WIN32_FIND_DATAW fd;
            if (SUCCEEDED(psl->GetPath(target, MAX_PATH, &fd, SLGP_RAWPATH)))
                out = target;
        }
        pf->Release();
    }
    psl->Release();
    return out;
}

static void ScanStartMenuDir(const std::wstring& dir, std::vector<AppInfo>& apps)
{
    if (GetFileAttributesW(dir.c_str()) == INVALID_FILE_ATTRIBUTES) return;
    std::vector<std::wstring> stack = { dir };
    int visited = 0;

    while (!stack.empty() && visited < 4000)
    {
        std::wstring cur = stack.back();
        stack.pop_back();
        visited++;

        WIN32_FIND_DATAW fd;
        HANDLE h = FindFirstFileW((cur + L"\\*").c_str(), &fd);
        if (h == INVALID_HANDLE_VALUE) continue;
        do {
            if (!wcscmp(fd.cFileName, L".") || !wcscmp(fd.cFileName, L"..")) continue;
            std::wstring full = cur + L"\\" + fd.cFileName;
            if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
            {
                stack.push_back(full);
            }
            else
            {
                std::wstring ext = fd.cFileName;
                size_t dot = ext.find_last_of(L'.');
                if (dot == std::wstring::npos) continue;
                if (wlower(ext.substr(dot)) != L".lnk") continue;

                std::wstring target = ResolveLnk(full);
                if (target.empty()) continue;
                std::wstring tl = wlower(target);
                if (tl.find(L".exe") == std::wstring::npos) continue;

                std::wstring name = ext.substr(0, dot);
                std::wstring nl = wlower(name);
                bool junk = IsJunkName(nl) || wcontains(nl, L"uninstall") || wcontains(nl, L"حذف");

                wchar_t winDir[MAX_PATH];
                GetWindowsDirectoryW(winDir, MAX_PATH);
                std::wstring wl = wlower(winDir);
                if (wcontains(tl, wl)) continue; // skip windows components

                AppInfo a;
                a.name = name;
                a.exePath = target;
                a.installLocation = target.substr(0, target.find_last_of(L'\\'));
                a.source = L"میانبر";
                a.isGame = false;
                a.nameLower = nl;
                if (!junk) apps.push_back(std::move(a));
            }
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
}

static std::vector<AppInfo> ScanStartMenu()
{
    std::vector<AppInfo> apps;
    wchar_t buf[MAX_PATH];

    if (SUCCEEDED(SHGetFolderPathW(nullptr, CSIDL_COMMON_PROGRAMS, nullptr, SHGFP_TYPE_CURRENT, buf)))
        ScanStartMenuDir(buf, apps);
    if (SUCCEEDED(SHGetFolderPathW(nullptr, CSIDL_PROGRAMS, nullptr, SHGFP_TYPE_CURRENT, buf)))
        ScanStartMenuDir(buf, apps);
    return apps;
}

static std::wstring FindSteamPath()
{
    std::wstring p = RegReadStr(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath");
    if (p.empty()) p = RegReadStr(HKEY_LOCAL_MACHINE, L"SOFTWARE\\WOW6432Node\\Valve\\Steam", L"SteamPath");
    if (p.empty()) p = RegReadStr(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Valve\\Steam", L"SteamPath");
    return p;
}

static std::vector<AppInfo> ScanSteam()
{
    std::vector<AppInfo> apps;
    std::wstring steamPath = FindSteamPath();
    if (steamPath.empty()) return apps;

    std::vector<std::wstring> libs = { steamPath + L"\\steamapps" };
    std::wstring vdf = ReadFileUtf8(steamPath + L"\\steamapps\\libraryfolders.vdf");
    if (!vdf.empty())
    {
        std::wstring pat = L"\"path\"";
        size_t pos = 0;
        while ((pos = vdf.find(pat, pos)) != std::wstring::npos)
        {
            size_t q = vdf.find(L'"', pos + pat.size());
            if (q != std::wstring::npos)
            {
                size_t q2 = vdf.find(L'"', q + 1);
                if (q2 != std::wstring::npos)
                    libs.push_back(vdf.substr(q + 1, q2 - q - 1) + L"\\steamapps");
            }
            pos += pat.size();
        }
    }

    for (const auto& lib : libs)
    {
        if (GetFileAttributesW(lib.c_str()) == INVALID_FILE_ATTRIBUTES) continue;
        WIN32_FIND_DATAW fd;
        HANDLE h = FindFirstFileW((lib + L"\\appmanifest_*.acf").c_str(), &fd);
        if (h == INVALID_HANDLE_VALUE) continue;
        do {
            std::wstring content = ReadFileUtf8(lib + L"\\" + fd.cFileName);
            std::wstring name = VdfGet(content, L"name");
            std::wstring installdir = VdfGet(content, L"installdir");
            if (name.empty() || installdir.empty()) continue;
            std::wstring install = lib + L"\\common\\" + installdir;
            if (GetFileAttributesW(install.c_str()) == INVALID_FILE_ATTRIBUTES) continue;

            AppInfo a;
            a.name = name;
            a.installLocation = install;
            a.exePath = FindMainExe(install, name);
            a.source = L"Steam";
            a.isGame = true;
            a.nameLower = wlower(name);
            apps.push_back(std::move(a));
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
    return apps;
}

static std::vector<AppInfo> ScanEpic()
{
    std::vector<AppInfo> apps;
    wchar_t common[MAX_PATH];
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_COMMON_APPDATA, nullptr, SHGFP_TYPE_CURRENT, common))) return apps;
    std::wstring dir = std::wstring(common) + L"\\Epic\\EpicGamesLauncher\\Data\\Manifests";
    if (GetFileAttributesW(dir.c_str()) == INVALID_FILE_ATTRIBUTES) return apps;

    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW((dir + L"\\*.item").c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return apps;
    do {
        std::wstring content = ReadFileUtf8(dir + L"\\" + fd.cFileName);
        std::wstring name = JsonGet(content, L"DisplayName");
        std::wstring install = JsonGet(content, L"InstallLocation");
        std::wstring launch = JsonGet(content, L"LaunchExecutable");
        if (name.empty() || install.empty()) continue;

        std::wstring exe;
        if (!launch.empty())
        {
            std::replace(launch.begin(), launch.end(), L'/', L'\\');
            exe = install + L"\\" + launch;
            if (GetFileAttributesW(exe.c_str()) == INVALID_FILE_ATTRIBUTES) exe.clear();
        }
        if (exe.empty()) exe = FindMainExe(install, name);

        AppInfo a;
        a.name = name;
        a.installLocation = install;
        a.exePath = exe;
        a.source = L"Epic";
        a.isGame = true;
        a.nameLower = wlower(name);
        apps.push_back(std::move(a));
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    return apps;
}

static std::vector<AppInfo> ScanUbisoft()
{
    std::vector<AppInfo> apps;
    const wchar_t* subs[] = {
        L"SOFTWARE\\Ubisoft\\Launcher\\Installs",
        L"SOFTWARE\\WOW6432Node\\Ubisoft\\Launcher\\Installs"
    };
    for (const wchar_t* sub : subs)
    {
        HKEY base;
        if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, sub, 0, KEY_READ, &base) != ERROR_SUCCESS) continue;
        DWORD idx = 0;
        wchar_t keyName[256];
        for (;;)
        {
            DWORD len = 256;
            if (RegEnumKeyExW(base, idx++, keyName, &len, nullptr, nullptr, nullptr, nullptr) != ERROR_SUCCESS)
                break;
            HKEY k;
            if (RegOpenKeyExW(base, keyName, 0, KEY_READ, &k) == ERROR_SUCCESS)
            {
                std::wstring install = ReadValueStr(k, L"InstallDir");
                if (!install.empty())
                {
                    AppInfo a;
                    a.name = keyName;
                    a.installLocation = install;
                    a.exePath = FindMainExe(install, keyName);
                    a.source = L"Ubisoft";
                    a.isGame = true;
                    a.nameLower = wlower(keyName);
                    apps.push_back(std::move(a));
                }
                RegCloseKey(k);
            }
        }
        RegCloseKey(base);
    }
    return apps;
}

// ---------------------------------------------------------------------------
// Parallel scan coordinator
// ---------------------------------------------------------------------------
struct ScanJob
{
    std::vector<AppInfo>* out;
    HKEY root;
    std::wstring sub;
    int kind; // 0 registry, 1 startmenu, 2 steam, 3 epic, 4 ubisoft
};

static DWORD WINAPI ScanWorker(LPVOID p)
{
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    ScanJob* j = (ScanJob*)p;
    switch (j->kind)
    {
    case 0: *j->out = ScanUninstall(j->root, j->sub.c_str()); break;
    case 1: *j->out = ScanStartMenu(); break;
    case 2: *j->out = ScanSteam(); break;
    case 3: *j->out = ScanEpic(); break;
    case 4: *j->out = ScanUbisoft(); break;
    }
    CoUninitialize();
    return 0;
}

static void Dedupe(std::vector<AppInfo>& apps)
{
    std::set<std::wstring> seen;
    std::vector<AppInfo> out;
    out.reserve(apps.size());
    for (auto& a : apps)
    {
        std::wstring key = !a.exePath.empty() ? L"exe:" + wlower(a.exePath)
                                              : L"name:" + wlower(a.name + L"|" + a.publisher);
        if (seen.insert(key).second) out.push_back(std::move(a));
    }
    apps = std::move(out);
}

static std::vector<AppInfo> ScanAll()
{
    std::vector<AppInfo> r[7];
    ScanJob jobs[7] = {
        { &r[0], HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", 0 },
        { &r[1], HKEY_LOCAL_MACHINE, L"SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", 0 },
        { &r[2], HKEY_CURRENT_USER, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", 0 },
        { &r[3], nullptr, L"", 1 },
        { &r[4], nullptr, L"", 2 },
        { &r[5], nullptr, L"", 3 },
        { &r[6], nullptr, L"", 4 },
    };

    HANDLE threads[7];
    for (int i = 0; i < 7; i++)
        threads[i] = CreateThread(nullptr, 0, ScanWorker, &jobs[i], 0, nullptr);

    WaitForMultipleObjects(7, threads, TRUE, INFINITE);
    for (int i = 0; i < 7; i++) CloseHandle(threads[i]);

    std::vector<AppInfo> all;
    for (int i = 0; i < 7; i++) all.insert(all.end(), r[i].begin(), r[i].end());

    for (auto& a : all)
        if (!a.isGame) a.isGame = LooksLikeGame(a);

    Dedupe(all);
    return all;
}

// ---------------------------------------------------------------------------
// Scan cache (fast startup)
// ---------------------------------------------------------------------------
static std::wstring CachePath()
{
    return GetDataDir() + L"\\scan_cache.txt";
}

static void SaveCache(const std::vector<AppInfo>& apps)
{
    std::wstring dir = GetDataDir();
    if (dir.empty()) return;
    CreateDirectoryW(dir.c_str(), nullptr);

    auto esc = [](std::wstring s) {
        for (auto& c : s) if (c == L'\t' || c == L'\r' || c == L'\n') c = L' ';
        return s;
    };

    std::wstring text = L"CWSCAN1\n";
    for (const auto& a : apps)
    {
        text += (a.isGame ? L"1" : L"0");
        text += L"\t" + esc(a.name);
        text += L"\t" + esc(a.publisher);
        text += L"\t" + esc(a.version);
        text += L"\t" + esc(a.installLocation);
        text += L"\t" + esc(a.exePath);
        text += L"\t" + esc(a.source);
        text += L"\n";
    }

    std::string u8 = lic::WideToUtf8(text);
    HANDLE h = CreateFileW(CachePath().c_str(), GENERIC_WRITE, 0, nullptr,
                           CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD w = 0;
    WriteFile(h, u8.data(), (DWORD)u8.size(), &w, nullptr);
    CloseHandle(h);
}

static std::vector<AppInfo> LoadCache()
{
    std::vector<AppInfo> apps;
    std::wstring text = ReadFileUtf8(CachePath());
    if (text.empty()) return apps;

    std::vector<std::wstring> lines;
    size_t pos = 0;
    while (pos <= text.size())
    {
        size_t nl = text.find(L'\n', pos);
        if (nl == std::wstring::npos) { lines.push_back(text.substr(pos)); break; }
        lines.push_back(text.substr(pos, nl - pos));
        pos = nl + 1;
    }
    if (lines.empty() || wtrim(lines[0]) != L"CWSCAN1") return apps;

    for (size_t i = 1; i < lines.size(); i++)
    {
        std::wstring line = lines[i];
        if (wtrim(line).empty()) continue;
        std::vector<std::wstring> f;
        size_t p = 0;
        while (p <= line.size())
        {
            size_t t = line.find(L'\t', p);
            if (t == std::wstring::npos) { f.push_back(line.substr(p)); break; }
            f.push_back(line.substr(p, t - p));
            p = t + 1;
        }
        if (f.size() < 7) continue;
        AppInfo a;
        a.isGame = (f[0] == L"1");
        a.name = f[1]; a.publisher = f[2]; a.version = f[3];
        a.installLocation = f[4]; a.exePath = f[5]; a.source = f[6];
        a.nameLower = wlower(a.name);
        apps.push_back(std::move(a));
    }
    return apps;
}

// ---------------------------------------------------------------------------
// Windows Firewall via IDispatch (no netsh / no cmd)
// ---------------------------------------------------------------------------
static IDispatch* CreatePolicy()
{
    CLSID clsid;
    if (FAILED(CLSIDFromProgID(L"HNetCfg.FwPolicy2", &clsid))) return nullptr;
    IDispatch* p = nullptr;
    if (FAILED(CoCreateInstance(clsid, nullptr, CLSCTX_INPROC_SERVER, IID_IDispatch, (void**)&p))) return nullptr;
    return p;
}

static IDispatch* CreateRule()
{
    CLSID clsid;
    if (FAILED(CLSIDFromProgID(L"HNetCfg.FWRule", &clsid))) return nullptr;
    IDispatch* p = nullptr;
    if (FAILED(CoCreateInstance(clsid, nullptr, CLSCTX_INPROC_SERVER, IID_IDispatch, (void**)&p))) return nullptr;
    return p;
}

static HRESULT DispGet(IDispatch* p, const wchar_t* name, VARIANT* out)
{
    DISPID dispid = 0;
    BSTR b = SysAllocString(name);
    if (!b) return E_OUTOFMEMORY;
    HRESULT hr = p->GetIDsOfNames(IID_NULL, &b, 1, LOCALE_USER_DEFAULT, &dispid);
    SysFreeString(b);
    if (FAILED(hr)) return hr;
    DISPPARAMS dp = {};
    return p->Invoke(dispid, IID_NULL, LOCALE_USER_DEFAULT, DISPATCH_PROPERTYGET, &dp, out, nullptr, nullptr);
}

static HRESULT DispCall(IDispatch* p, const wchar_t* name, VARIANT* args, unsigned n, VARIANT* ret)
{
    DISPID dispid = 0;
    BSTR b = SysAllocString(name);
    if (!b) return E_OUTOFMEMORY;
    HRESULT hr = p->GetIDsOfNames(IID_NULL, &b, 1, LOCALE_USER_DEFAULT, &dispid);
    SysFreeString(b);
    if (FAILED(hr)) return hr;
    DISPPARAMS dp = { args, nullptr, n, 0 };
    return p->Invoke(dispid, IID_NULL, LOCALE_USER_DEFAULT, DISPATCH_METHOD, &dp, ret, nullptr, nullptr);
}

static bool DispPut(IDispatch* p, const wchar_t* name, VARIANT& val)
{
    DISPID dispid = 0;
    BSTR b = SysAllocString(name);
    if (!b) return false;
    HRESULT hr = p->GetIDsOfNames(IID_NULL, &b, 1, LOCALE_USER_DEFAULT, &dispid);
    SysFreeString(b);
    if (FAILED(hr)) return false;
    DISPID dispidPut = DISPID_PROPERTYPUT;
    DISPPARAMS dp = { &val, &dispidPut, 1, 1 };
    return SUCCEEDED(p->Invoke(dispid, IID_NULL, LOCALE_USER_DEFAULT, DISPATCH_PROPERTYPUT, &dp, nullptr, nullptr, nullptr));
}

static bool DispPutString(IDispatch* p, const wchar_t* name, const std::wstring& v)
{
    VARIANT a; VariantInit(&a);
    a.vt = VT_BSTR; a.bstrVal = SysAllocString(v.c_str());
    bool ok = a.bstrVal ? DispPut(p, name, a) : false;
    VariantClear(&a);
    return ok;
}

static bool DispPutLong(IDispatch* p, const wchar_t* name, long v)
{
    VARIANT a; VariantInit(&a);
    a.vt = VT_I4; a.lVal = v;
    bool ok = DispPut(p, name, a);
    VariantClear(&a);
    return ok;
}

static bool DispPutBool(IDispatch* p, const wchar_t* name, bool v)
{
    VARIANT a; VariantInit(&a);
    a.vt = VT_BOOL; a.boolVal = v ? VARIANT_TRUE : VARIANT_FALSE;
    bool ok = DispPut(p, name, a);
    VariantClear(&a);
    return ok;
}

static IDispatch* DispGetDispatch(IDispatch* p, const wchar_t* name)
{
    VARIANT v; VariantInit(&v);
    IDispatch* out = nullptr;
    if (SUCCEEDED(DispGet(p, name, &v)))
    {
        if (v.vt == VT_DISPATCH) { out = v.pdispVal; v.pdispVal = nullptr; }
        else if (v.vt == VT_UNKNOWN && v.punkVal) v.punkVal->QueryInterface(IID_IDispatch, (void**)&out);
        VariantClear(&v);
    }
    return out;
}

static bool DispGetString(IDispatch* p, const wchar_t* name, std::wstring& out)
{
    VARIANT v; VariantInit(&v);
    if (FAILED(DispGet(p, name, &v))) return false;
    bool ok = v.vt == VT_BSTR && v.bstrVal;
    if (ok) out = v.bstrVal;
    VariantClear(&v);
    return ok;
}

static bool DispGetBool(IDispatch* p, const wchar_t* name, bool& out)
{
    VARIANT v; VariantInit(&v);
    if (FAILED(DispGet(p, name, &v))) return false;
    bool ok = v.vt == VT_BOOL;
    if (ok) out = (v.boolVal == VARIANT_TRUE);
    VariantClear(&v);
    return ok;
}

static IEnumVARIANT* DispGetEnum(IDispatch* p)
{
    DISPPARAMS dp = {};
    VARIANT v; VariantInit(&v);
    HRESULT hr = p->Invoke(DISPID_NEWENUM, IID_NULL, LOCALE_USER_DEFAULT, DISPATCH_PROPERTYGET, &dp, &v, nullptr, nullptr);
    IEnumVARIANT* en = nullptr;
    if (SUCCEEDED(hr))
    {
        if (v.vt == VT_UNKNOWN && v.punkVal) v.punkVal->QueryInterface(IID_IEnumVARIANT, (void**)&en);
        else if (v.vt == VT_DISPATCH && v.pdispVal) v.pdispVal->QueryInterface(IID_IEnumVARIANT, (void**)&en);
    }
    VariantClear(&v);
    return en;
}

static std::set<std::wstring> FirewallGetBlockedPaths()
{
    std::set<std::wstring> out;
    IDispatch* policy = CreatePolicy();
    if (!policy) return out;
    IDispatch* rules = DispGetDispatch(policy, L"Rules");
    policy->Release();
    if (!rules) return out;

    IEnumVARIANT* en = DispGetEnum(rules);
    if (en)
    {
        VARIANT item; VariantInit(&item);
        ULONG fetched = 0;
        while (en->Next(1, &item, &fetched) == S_OK && fetched == 1)
        {
            if (item.vt == VT_DISPATCH)
            {
                std::wstring nm;
                if (DispGetString(item.pdispVal, L"Name", nm) && nm.compare(0, 3, L"CW_") == 0)
                {
                    std::wstring app;
                    if (DispGetString(item.pdispVal, L"ApplicationName", app) && !app.empty())
                        out.insert(wlower(app));
                }
            }
            VariantClear(&item);
        }
        en->Release();
    }
    rules->Release();
    return out;
}

static bool FirewallSetBlocked(const std::wstring& exe, bool blocked)
{
    if (exe.empty()) return false;
    IDispatch* policy = CreatePolicy();
    if (!policy) return false;
    IDispatch* rules = DispGetDispatch(policy, L"Rules");
    policy->Release();
    if (!rules) return false;

    std::wstring name = RuleName(exe);
    bool ok = true;

    VARIANT a; VariantInit(&a);
    a.vt = VT_BSTR; a.bstrVal = SysAllocString(name.c_str());
    DispCall(rules, L"Remove", &a, 1, nullptr);
    VariantClear(&a);

    if (blocked)
    {
        IDispatch* rule = CreateRule();
        if (!rule) ok = false;
        else
        {
            DispPutString(rule, L"Name", name);
            DispPutString(rule, L"Description", L"Connect Wifi - block internet access");
            DispPutString(rule, L"ApplicationName", exe);
            DispPutLong(rule, L"Protocol", 256);
            DispPutLong(rule, L"Action", 0);
            DispPutLong(rule, L"Direction", 2);
            DispPutBool(rule, L"Enabled", true);
            DispPutString(rule, L"InterfaceTypes", L"All");
            DispPutLong(rule, L"Profiles", 0x7FFFFFFF);

            VARIANT b; VariantInit(&b);
            b.vt = VT_DISPATCH; b.pdispVal = rule;
            HRESULT hr = DispCall(rules, L"Add", &b, 1, nullptr);
            VariantClear(&b);
            ok = SUCCEEDED(hr);
        }
    }
    rules->Release();
    return ok;
}

// ---------------------------------------------------------------------------
// On-demand elevation (UAC only when a firewall change is needed)
// ---------------------------------------------------------------------------
static std::wstring PendingPath() { wchar_t t[MAX_PATH]; GetTempPathW(MAX_PATH, t); return std::wstring(t) + L"connectwifi_pending.bin"; }
static std::wstring ResultPath()  { wchar_t t[MAX_PATH]; GetTempPathW(MAX_PATH, t); return std::wstring(t) + L"connectwifi_result.bin"; }

static void WritePending(const std::wstring& exe, bool block)
{
    HANDLE h = CreateFileW(PendingPath().c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD action = block ? 1 : 0;
    DWORD w = 0;
    WriteFile(h, &action, sizeof(action), &w, nullptr);
    WriteFile(h, exe.c_str(), (DWORD)((exe.size() + 1) * sizeof(wchar_t)), &w, nullptr);
    CloseHandle(h);
}

static bool ReadPending(std::wstring& exe, bool& block)
{
    HANDLE h = CreateFileW(PendingPath().c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD sz = GetFileSize(h, nullptr);
    if (sz < 4) { CloseHandle(h); return false; }
    std::vector<char> buf(sz);
    DWORD rd = 0;
    ReadFile(h, buf.data(), sz, &rd, nullptr);
    CloseHandle(h);

    DWORD action = 0;
    memcpy(&action, buf.data(), 4);
    block = action != 0;
    int chars = (int)((sz - 4) / sizeof(wchar_t));
    exe.assign((wchar_t*)(buf.data() + 4), chars > 0 ? chars - 1 : 0);
    return true;
}

static void WriteResult(bool ok, const std::wstring& msg)
{
    HANDLE h = CreateFileW(ResultPath().c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD v = ok ? 1 : 0, w = 0;
    WriteFile(h, &v, sizeof(v), &w, nullptr);
    WriteFile(h, msg.c_str(), (DWORD)((msg.size() + 1) * sizeof(wchar_t)), &w, nullptr);
    CloseHandle(h);
}

static bool ReadResult(std::wstring& msg)
{
    HANDLE h = CreateFileW(ResultPath().c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD sz = GetFileSize(h, nullptr);
    if (sz < 4) { CloseHandle(h); return false; }
    std::vector<char> buf(sz);
    DWORD rd = 0;
    ReadFile(h, buf.data(), sz, &rd, nullptr);
    CloseHandle(h);
    DWORD ok = 0;
    memcpy(&ok, buf.data(), 4);
    int chars = (int)((sz - 4) / sizeof(wchar_t));
    msg.assign((wchar_t*)(buf.data() + 4), chars > 0 ? chars - 1 : 0);
    DeleteFileW(ResultPath().c_str());
    return ok != 0;
}

// runs elevated (called with --apply-pending)
static int ApplyPendingElevated()
{
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    std::wstring exe; bool block = false;
    if (!ReadPending(exe, block))
    {
        WriteResult(false, L"اطلاعات درخواست یافت نشد.");
        CoUninitialize();
        return 1;
    }
    bool ok = FirewallSetBlocked(exe, block);
    DeleteFileW(PendingPath().c_str());
    WriteResult(ok, ok ? L"اعمال شد." : L"خطا در اعمال قانون فایروال.");
    CoUninitialize();
    return ok ? 0 : 1;
}

// applies a firewall change; elevates on demand and waits for completion
static bool FirewallApply(const std::wstring& exe, bool block, std::wstring& msg)
{
    if (IsUserAnAdmin())
    {
        bool ok = FirewallSetBlocked(exe, block);
        msg = ok ? L"اعمال شد." : L"خطا در اعمال قانون فایروال.";
        return ok;
    }

    WritePending(exe, block);
    wchar_t self[MAX_PATH];
    GetModuleFileNameW(g_hInst, self, MAX_PATH);

    SHELLEXECUTEINFOW sei;
    ZeroMemory(&sei, sizeof(sei));
    sei.cbSize = sizeof(sei);
    sei.fMask = SEE_MASK_NOCLOSEPROCESS;
    sei.lpVerb = L"runas";
    sei.lpFile = self;
    sei.lpParameters = L"--apply-pending";
    sei.nShow = SW_HIDE;

    if (!ShellExecuteExW(&sei))
    {
        msg = L"اجازه‌ی مدیریت داده نشد.";
        return false;
    }
    if (sei.hProcess)
    {
        WaitForSingleObject(sei.hProcess, 20000);
        CloseHandle(sei.hProcess);
    }
    return ReadResult(msg);
}

// ---------------------------------------------------------------------------
// License storage + dialog
// ---------------------------------------------------------------------------
static void LicenseSave(const std::wstring& key)
{
    HKEY k;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, L"Software\\ConnectWifi\\License", 0, nullptr, 0,
                        KEY_WRITE, nullptr, &k, nullptr) == ERROR_SUCCESS)
    {
        RegSetValueExW(k, L"Key", 0, REG_SZ, (const BYTE*)key.c_str(),
                       (DWORD)((key.size() + 1) * sizeof(wchar_t)));
        RegCloseKey(k);
    }
}

static void LicenseLoad()
{
    std::wstring key = RegReadStr(HKEY_CURRENT_USER, L"Software\\ConnectWifi\\License", L"Key");
    if (key.empty()) { g_license = lic::LicenseInfo(); return; }
    g_license = lic::VerifyLicense(key);
}

static bool g_licClosed = false;
static bool g_licResult = false;
static HWND g_licDlg = nullptr, g_licEdit = nullptr, g_licMsg = nullptr;

static LRESULT CALLBACK LicWndProc(HWND h, UINT msg, WPARAM w, LPARAM l)
{
    switch (msg)
    {
    case WM_CREATE:
    {
        g_licEdit = CreateWindowExW(WS_EX_LAYOUTRTL, L"EDIT", L"",
                                    WS_CHILD | WS_VISIBLE | WS_TABSTOP | ES_UPPERCASE,
                                    20, 90, 400, 30, h, (HMENU)IDC_LIC_EDIT, g_hInst, nullptr);
        SendMessageW(g_licEdit, WM_SETFONT, (WPARAM)g_fBody, TRUE);

        g_licMsg = CreateWindowExW(WS_EX_LAYOUTRTL, L"STATIC", L"",
                                   WS_CHILD | WS_VISIBLE | SS_RIGHT,
                                   20, 130, 400, 24, h, (HMENU)IDC_LIC_MSG, g_hInst, nullptr);
        SendMessageW(g_licMsg, WM_SETFONT, (WPARAM)g_fSmall, TRUE);

        HWND ok = CreateWindowExW(WS_EX_LAYOUTRTL, L"BUTTON", L"فعال‌سازی",
                                  WS_CHILD | WS_VISIBLE | WS_TABSTOP,
                                  300, 170, 120, 34, h, (HMENU)IDC_LIC_OK, g_hInst, nullptr);
        SendMessageW(ok, WM_SETFONT, (WPARAM)g_fTab, TRUE);
        HWND skip = CreateWindowExW(WS_EX_LAYOUTRTL, L"BUTTON", L"ادامه با نسخه ارزیابی",
                                    WS_CHILD | WS_VISIBLE | WS_TABSTOP,
                                    130, 170, 160, 34, h, (HMENU)IDC_LIC_SKIP, g_hInst, nullptr);
        SendMessageW(skip, WM_SETFONT, (WPARAM)g_fTab, TRUE);
        return 0;
    }
    case WM_COMMAND:
    {
        int id = LOWORD(w);
        if (id == IDC_LIC_OK)
        {
            std::wstring key = GetEditText(g_licEdit);
            lic::LicenseInfo li = lic::VerifyLicense(key);
            if (!li.valid)
            {
                SetWindowTextW(g_licMsg, L"کلید نامعتبر است.");
                return 0;
            }
            if (li.expired)
            {
                SetWindowTextW(g_licMsg, L"این کلید منقضی شده است.");
                return 0;
            }
            LicenseSave(key);
            g_license = li;
            g_licResult = true;
            DestroyWindow(h);
            return 0;
        }
        if (id == IDC_LIC_SKIP)
        {
            g_licResult = false;
            DestroyWindow(h);
            return 0;
        }
        return 0;
    }
    case WM_CTLCOLORSTATIC:
    {
        HDC dc = (HDC)w;
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, C_TEXT);
        return (LRESULT)g_bBg;
    }
    case WM_CTLCOLOREDIT:
    {
        HDC dc = (HDC)w;
        SetBkColor(dc, C_CARD);
        SetTextColor(dc, C_TEXT);
        return (LRESULT)g_bCard;
    }
    case WM_ERASEBKGND:
    {
        RECT rc; GetClientRect(h, &rc);
        FillRect((HDC)w, &rc, g_bBg);
        HBRUSH panel = CreateSolidBrush(C_PANEL);
        HPEN pen = CreatePen(PS_SOLID, 1, C_BORDER);
        HGDIOBJ ob = SelectObject((HDC)w, panel), op = SelectObject((HDC)w, pen);
        RoundRect((HDC)w, 15, 15, rc.right - 15, rc.bottom - 15, 12, 12);
        SelectObject((HDC)w, ob); SelectObject((HDC)w, op);
        DeleteObject(panel); DeleteObject(pen);

        SetBkMode((HDC)w, TRANSPARENT);
        SetTextColor((HDC)w, C_TEXT);
        RECT r = { 20, 20, rc.right - 20, 60 };
        DrawTextW((HDC)w, L"برای فعال‌سازی کامل برنامه، کلید مجوز را وارد کنید.", -1, &r, DT_RIGHT | DT_WORDBREAK | DT_RTLREADING);
        return 1;
    }
    case WM_CLOSE:
        g_licResult = false;
        DestroyWindow(h);
        return 0;
    case WM_DESTROY:
        g_licClosed = true;
        return 0;
    }
    return DefWindowProcW(h, msg, w, l);
}

static bool RunLicenseDialog(HWND parent)
{
    g_licClosed = false;
    g_licResult = false;

    g_licDlg = CreateWindowExW(0, LIC_CLASS, L"ثبت مجوز",
                               WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU,
                               CW_USEDEFAULT, CW_USEDEFAULT, 460, 230,
                               parent, nullptr, g_hInst, nullptr);
    if (!g_licDlg) return false;

    RECT rc; GetWindowRect(g_licDlg, &rc);
    int w = rc.right - rc.left, h = rc.bottom - rc.top;
    int sx = GetSystemMetrics(SM_CXSCREEN), sy = GetSystemMetrics(SM_CYSCREEN);
    SetWindowPos(g_licDlg, nullptr, (sx - w) / 2, (sy - h) / 2, 0, 0, SWP_NOSIZE | SWP_NOZORDER);

    ShowWindow(g_licDlg, SW_SHOW);
    UpdateWindow(g_licDlg);

    MSG m;
    while (!g_licClosed && GetMessageW(&m, nullptr, 0, 0))
    {
        if (!IsDialogMessageW(g_licDlg, &m))
        {
            TranslateMessage(&m);
            DispatchMessageW(&m);
        }
    }
    g_licDlg = nullptr;
    return g_licResult;
}

// ---------------------------------------------------------------------------
// GDI helpers
// ---------------------------------------------------------------------------
struct BufferedDC
{
    HDC dc = nullptr, mem = nullptr;
    HBITMAP bmp = nullptr, old = nullptr;
    RECT rc{};

    bool Begin(HWND h)
    {
        dc = GetDC(h);
        GetClientRect(h, &rc);
        mem = CreateCompatibleDC(dc);
        bmp = CreateCompatibleBitmap(dc, rc.right, rc.bottom);
        old = (HBITMAP)SelectObject(mem, bmp);
        return true;
    }
    void End(HWND h)
    {
        BitBlt(dc, 0, 0, rc.right, rc.bottom, mem, 0, 0, SRCCOPY);
        SelectObject(mem, old);
        DeleteObject(bmp);
        DeleteDC(mem);
        ReleaseDC(h, dc);
    }
};

static void DrawRoundRect(HDC dc, RECT rc, int radius, COLORREF color, int penWidth, COLORREF border)
{
    HBRUSH b = CreateSolidBrush(color);
    HPEN p = CreatePen(PS_SOLID, penWidth, border);
    HGDIOBJ ob = SelectObject(dc, b), op = SelectObject(dc, p);
    RoundRect(dc, rc.left, rc.top, rc.right, rc.bottom, radius, radius);
    SelectObject(dc, ob);
    SelectObject(dc, op);
    DeleteObject(b);
    DeleteObject(p);
}

static COLORREF LerpColor(COLORREF a, COLORREF b, double t)
{
    return RGB((int)(GetRValue(a) + (GetRValue(b) - GetRValue(a)) * t),
               (int)(GetGValue(a) + (GetGValue(b) - GetGValue(a)) * t),
               (int)(GetBValue(a) + (GetBValue(b) - GetBValue(a)) * t));
}

// ---------------------------------------------------------------------------
// PillTab custom control
// ---------------------------------------------------------------------------
struct PillData
{
    std::wstring text;
    bool selected = false;
    bool hover = false;
    bool isButton = false;
};

static void PillSetSelected(HWND h, bool sel)
{
    auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
    if (!d) return;
    d->selected = sel;
    InvalidateRect(h, nullptr, FALSE);
}

static void PillSetButtonStyle(HWND h)
{
    auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
    if (d) d->isButton = true;
}

static void PillSetText(HWND h, const std::wstring& t)
{
    auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
    if (!d) return;
    d->text = t;
    InvalidateRect(h, nullptr, FALSE);
}

static LRESULT CALLBACK PillWndProc(HWND h, UINT msg, WPARAM w, LPARAM l)
{
    switch (msg)
    {
    case WM_NCCREATE:
        SetWindowLongPtrW(h, GWLP_USERDATA, (LONG_PTR)new PillData());
        return TRUE;
    case WM_NCDESTROY:
        delete (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        SetWindowLongPtrW(h, GWLP_USERDATA, 0);
        return 0;
    case WM_MOUSEMOVE:
    {
        auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        if (d && !d->hover)
        {
            d->hover = true;
            TRACKMOUSEEVENT tme = { sizeof(tme), TME_LEAVE, h, 0 };
            TrackMouseEvent(&tme);
            InvalidateRect(h, nullptr, FALSE);
        }
        return 0;
    }
    case WM_MOUSELEAVE:
    {
        auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        if (d) { d->hover = false; InvalidateRect(h, nullptr, FALSE); }
        return 0;
    }
    case WM_LBUTTONUP:
    {
        SendMessageW(GetParent(h), WM_COMMAND, MAKEWPARAM(GetDlgCtrlID(h), BN_CLICKED), (LPARAM)h);
        return 0;
    }
    case WM_PAINT:
    {
        auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(h, &ps);
        BufferedDC buf;
        buf.Begin(h);
        FillRect(buf.mem, &buf.rc, g_bBg);
        COLORREF bg = d && d->selected ? C_ACCENT : (d && d->hover ? C_CARDHOV : C_CARD);
        COLORREF bd = d && d->selected ? C_ACCENT : C_BORDER;
        DrawRoundRect(buf.mem, buf.rc, buf.rc.bottom, bg, 1, bd);
        SetBkMode(buf.mem, TRANSPARENT);
        SetTextColor(buf.mem, d && d->isButton ? C_TEXT : (d && d->selected ? RGB(255, 255, 255) : C_SECOND));
        SelectObject(buf.mem, g_fTab);
        DrawTextW(buf.mem, d ? d->text.c_str() : L"", -1, &buf.rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_RTLREADING);
        buf.End(h);
        EndPaint(h, &ps);
        return 0;
    }
    case WM_ERASEBKGND:
        return 1;
    }
    return DefWindowProcW(h, msg, w, l);
}

// ---------------------------------------------------------------------------
// ToggleSwitch custom control (animated)
// ---------------------------------------------------------------------------
struct ToggleData
{
    bool on = true;
    double progress = 1.0;
    double target = 1.0;
    UINT_PTR timer = 0;
};

static void ToggleSetOn(HWND h, bool on, bool animate)
{
    auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
    if (!d) return;
    d->on = on;
    d->target = on ? 1.0 : 0.0;
    if (!animate)
    {
        d->progress = d->target;
        if (d->timer) { KillTimer(h, d->timer); d->timer = 0; }
    }
    else if (!d->timer)
    {
        d->timer = SetTimer(h, 1, 10, nullptr);
    }
    InvalidateRect(h, nullptr, FALSE);
}

static bool ToggleIsOn(HWND h)
{
    auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
    return d ? d->on : true;
}

static LRESULT CALLBACK ToggleWndProc(HWND h, UINT msg, WPARAM w, LPARAM l)
{
    switch (msg)
    {
    case WM_NCCREATE:
    {
        SetWindowLongPtrW(h, GWLP_USERDATA, (LONG_PTR)new ToggleData());
        return TRUE;
    }
    case WM_NCDESTROY:
    {
        auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        if (d && d->timer) KillTimer(h, d->timer);
        delete d;
        SetWindowLongPtrW(h, GWLP_USERDATA, 0);
        return 0;
    }
    case WM_TIMER:
    {
        auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        if (!d) return 0;
        double delta = d->target - d->progress;
        if (fabs(delta) < 0.05) { d->progress = d->target; KillTimer(h, d->timer); d->timer = 0; }
        else d->progress += (delta > 0 ? 1 : -1) * 0.14;
        InvalidateRect(h, nullptr, FALSE);
        return 0;
    }
    case WM_LBUTTONUP:
    {
        auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        if (d) ToggleSetOn(h, !d->on, true);
        SendMessageW(GetParent(h), WM_COMMAND, MAKEWPARAM(IDC_TOGGLE, BN_CLICKED), (LPARAM)h);
        return 0;
    }
    case WM_PAINT:
    {
        auto* d = (ToggleData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(h, &ps);
        BufferedDC buf;
        buf.Begin(h);
        FillRect(buf.mem, &buf.rc, g_bBg);

        double p = d ? d->progress : 1.0;
        int tw = buf.rc.right, th = buf.rc.bottom;
        int pad = S(3), thumb = th - 2 * pad;
        RECT track = { 0, 0, tw, th };
        DrawRoundRect(buf.mem, track, th, LerpColor(C_DANGER, C_ACCENT, p), 1, C_BORDER);

        int cx = pad + (int)((tw - thumb - 2 * pad) * p);
        HBRUSH white = CreateSolidBrush(RGB(255, 255, 255));
        HGDIOBJ old = SelectObject(buf.mem, white);
        Ellipse(buf.mem, cx, pad, cx + thumb, pad + thumb);
        SelectObject(buf.mem, old);
        DeleteObject(white);

        buf.End(h);
        EndPaint(h, &ps);
        return 0;
    }
    case WM_ERASEBKGND:
        return 1;
    }
    return DefWindowProcW(h, msg, w, l);
}

// ---------------------------------------------------------------------------
// Main window
// ---------------------------------------------------------------------------
static void SetText(HWND h, const std::wstring& t) { SetWindowTextW(h, t.c_str()); }

static void UpdateLicenseUi()
{
    g_eval = !g_license.valid || g_license.expired;
    if (g_licBtn)
    {
        PillSetText(g_licBtn, g_eval ? L"ثبت مجوز" : L"مجوز فعال");
    }
    if (g_subtitle)
    {
        if (g_eval)
            SetText(g_subtitle, L"نسخه ارزیابی — برای استفاده کامل، مجوز وارد کنید");
        else
        {
            std::wstring t = L"مجوز فعال";
            t += g_license.edition == 1 ? L" — نسخه حرفه‌ای" : L" — نسخه استاندارد";
            if (!g_license.name.empty()) t += L" — " + g_license.name;
            SetText(g_subtitle, t);
        }
    }
}

static void UpdateStatus(const std::wstring& t) { if (g_status) SetText(g_status, t); }

static void Layout(HWND h)
{
    RECT rc;
    GetClientRect(h, &rc);
    int W = rc.right, H = rc.bottom;
    int M = S(24);

    MoveWindow(g_logo, W - M - S(46), M, S(46), S(46), TRUE);
    MoveWindow(g_title, W - M - S(46) - S(12) - S(560), M - S(2), S(560), S(30), TRUE);
    MoveWindow(g_subtitle, W - M - S(46) - S(12) - S(680), M + S(28), S(680), S(24), TRUE);
    MoveWindow(g_refresh, M, M + S(4), S(130), S(38), TRUE);
    MoveWindow(g_licBtn, M + S(142), M + S(4), S(130), S(38), TRUE);

    int tabsY = M + S(66);
    MoveWindow(g_tabGames, W - M - S(150), tabsY, S(142), S(40), TRUE);
    MoveWindow(g_tabPrograms, W - M - S(150) - S(152), tabsY, S(144), S(40), TRUE);
    MoveWindow(g_search, M, tabsY, S(300), S(40), TRUE);

    int listTop = tabsY + S(52);
    int panelH = S(120);
    int statusH = S(36);
    int listH = H - listTop - panelH - statusH - M;
    if (listH < S(80)) listH = S(80);
    MoveWindow(g_list, M, listTop, W - 2 * M, listH, TRUE);

    int panelTop = listTop + listH;
    g_panelRect.left = M;
    g_panelRect.top = panelTop;
    g_panelRect.right = W - M;
    g_panelRect.bottom = panelTop + panelH;

    MoveWindow(g_icon, W - M - S(64), panelTop + S(12), S(48), S(48), TRUE);
    MoveWindow(g_name, W - M - S(64) - S(12) - S(560), panelTop + S(10), S(560), S(26), TRUE);
    MoveWindow(g_meta, W - M - S(64) - S(12) - S(640), panelTop + S(44), S(640), S(24), TRUE);

    MoveWindow(g_state, M + S(120), panelTop + S(46), S(80), S(24), TRUE);
    MoveWindow(g_toggle, M + S(210), panelTop + S(44), S(52), S(28), TRUE);
    MoveWindow(g_btnOpen, M + S(290), panelTop + S(40), S(150), S(38), TRUE);
    MoveWindow(g_btnChoose, M + S(450), panelTop + S(40), S(150), S(38), TRUE);

    MoveWindow(g_status, M, H - statusH, W - 2 * M, statusH, TRUE);
}

// icon loading with bounded cache (smart memory: max 512 cached icons)
struct IconSlot { std::wstring key; HICON icon; };
static std::vector<IconSlot> g_iconCache;

static int LoadIconFor(AppInfo& a)
{
    if (a.hIcon) return 0;
    for (const auto& s : g_iconCache)
        if (s.key == a.exePath) { a.hIcon = s.icon; a.iconIndex = 0; return 0; }

    SHFILEINFOW fi;
    ZeroMemory(&fi, sizeof(fi));
    if (!a.exePath.empty())
    {
        if (SHGetFileInfoW(a.exePath.c_str(), 0, &fi, sizeof(fi), SHGFI_ICON | SHGFI_LARGEICON))
            a.hIcon = fi.hIcon;
    }
    if (!a.hIcon)
    {
        ZeroMemory(&fi, sizeof(fi));
        SHGetFileInfoW(L"app.exe", FILE_ATTRIBUTE_NORMAL, &fi, sizeof(fi),
                       SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);
        a.hIcon = fi.hIcon;
    }

    if (g_iconCache.size() >= 512)
    {
        DestroyIcon(g_iconCache.front().icon);
        g_iconCache.erase(g_iconCache.begin());
    }
    g_iconCache.push_back({ a.exePath, a.hIcon });
    return 0;
}

static void UpdateDetails();
static void UpdateStats();

static void RebuildView()
{
    g_view.clear();
    std::wstring filter = wlower(wtrim(GetEditText(g_search)));

    for (size_t i = 0; i < g_apps.size(); i++)
    {
        AppInfo& a = g_apps[i];
        if ((a.isGame ? 0 : 1) != g_cat) continue;
        if (!filter.empty() &&
            a.nameLower.find(filter) == std::wstring::npos &&
            wlower(a.publisher).find(filter) == std::wstring::npos)
            continue;
        g_view.push_back((int)i);
    }

    std::stable_sort(g_view.begin(), g_view.end(), [&](int x, int y) {
        return g_apps[x].nameLower < g_apps[y].nameLower;
    });

    ListView_SetItemCountEx(g_list, (int)g_view.size(), LVSICF_NOINVALIDATEALL);
    ListView_SetItemState(g_list, -1, 0, LVIS_SELECTED | LVIS_FOCUSED);
    g_selectedRow = -1;
    g_selectedApp = -1;
    UpdateDetails();
    UpdateStats();
}

static void UpdateStats()
{
    int games = 0, programs = 0, blocked = 0;
    for (const auto& a : g_apps) { if (a.isGame) games++; else programs++; if (a.blocked) blocked++; }

    PillSetText(g_tabGames, L"بازی‌ها  (" + std::to_wstring(games) + L")");
    PillSetText(g_tabPrograms, L"برنامه‌ها  (" + std::to_wstring(programs) + L")");

    std::wstring st = std::to_wstring(games) + L" بازی و " + std::to_wstring(programs) +
                      L" برنامه پیدا شد  •  " + std::to_wstring(blocked) + L" مورد مسدود";
    if (!IsUserAnAdmin())
        st += L"  •  اجرا با دسترسی عادی (UAC هنگام مسدودسازی)";
    UpdateStatus(st);
}

static void UpdateDetails()
{
    g_selectedApp = -1;
    if (!g_list) return;

    int sel = ListView_GetNextItem(g_list, -1, LVNI_SELECTED);
    g_selectedRow = sel;
    if (sel < 0 || sel >= (int)g_view.size())
    {
        SetText(g_name, L"");
        SetText(g_meta, L"");
        SetText(g_state, L"");
        SendMessageW(g_icon, STM_SETICON, 0, 0);
        EnableWindow(g_toggle, FALSE);
        EnableWindow(g_btnOpen, FALSE);
        EnableWindow(g_btnChoose, FALSE);
        return;
    }

    int i = g_view[sel];
    if (i < 0 || i >= (int)g_apps.size()) return;
    AppInfo& a = g_apps[i];
    g_selectedApp = i;

    SetText(g_name, a.name);
    std::wstring meta = a.publisher;
    if (!a.version.empty())
    {
        if (!meta.empty()) meta += L"  ·  ";
        meta += std::wstring(L"نسخه ") + a.version;
    }
    std::wstring loc = !a.exePath.empty() ? a.exePath : a.installLocation;
    if (!loc.empty())
    {
        if (!meta.empty()) meta += L"  ·  ";
        meta += loc;
    }
    if (a.exePath.empty() && a.installLocation.empty())
    {
        if (!meta.empty()) meta += L"  ·  ";
        meta += L"فایل اجرایی یافت نشد";
    }
    SetText(g_meta, meta);
    SetText(g_state, a.blocked ? L"مسدود" : L"مجاز");

    LoadIconFor(a);
    SendMessageW(g_icon, STM_SETICON, (WPARAM)a.hIcon, 0);

    ToggleSetOn(g_toggle, !a.blocked, false);
    EnableWindow(g_toggle, TRUE);
    EnableWindow(g_btnOpen, TRUE);
    EnableWindow(g_btnChoose, TRUE);
}

static void ApplyToggle()
{
    if (g_selectedApp < 0 || g_selectedApp >= (int)g_apps.size()) return;
    int ai = g_selectedApp;
    AppInfo& a = g_apps[ai];

    if (g_eval)
    {
        Msg(g_main, L"برای مسدودسازی دسترسی اینترنت به مجوز نیاز است.\nکلید مجوز را وارد کنید.",
            L"نسخه ارزیابی", MB_OK | MB_ICONINFORMATION);
        if (RunLicenseDialog(g_main))
        {
            UpdateLicenseUi();
            if (g_eval) { ToggleSetOn(g_toggle, !a.blocked, true); return; }
        }
        else { ToggleSetOn(g_toggle, !a.blocked, true); return; }
    }

    bool allow = ToggleIsOn(g_toggle);
    if (allow && a.exePath.empty()) return;

    if (!allow && a.exePath.empty())
    {
        int r = Msg(g_main, L"برای این برنامه فایل اجرایی مشخصی پیدا نشد.\nمی‌خواهید فایل اجرایی (exe) را به‌صورت دستی انتخاب کنید؟",
                    L"انتخاب فایل اجرایی", MB_YESNO | MB_ICONQUESTION);
        if (r != IDYES) { ToggleSetOn(g_toggle, true, true); a.blocked = false; RebuildView(); return; }

        wchar_t buf[MAX_PATH * 2] = {};
        OPENFILENAMEW ofn;
        ZeroMemory(&ofn, sizeof(ofn));
        ofn.lStructSize = sizeof(ofn);
        ofn.hwndOwner = g_main;
        ofn.lpstrFilter = L"برنامه‌ها (*.exe)\0*.exe\0همه فایل‌ها (*.*)\0*.*\0";
        ofn.lpstrFile = buf;
        ofn.nMaxFile = MAX_PATH * 2;
        ofn.Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_EXPLORER;
        ofn.lpstrTitle = L"انتخاب فایل اجرایی";
        if (!GetOpenFileNameW(&ofn)) { ToggleSetOn(g_toggle, true, true); a.blocked = false; RebuildView(); return; }
        a.exePath = buf;
    }

    UpdateStatus(L"در حال اعمال…");
    std::wstring msg;
    bool ok = FirewallApply(a.exePath, !allow, msg);
    if (!ok)
    {
        ToggleSetOn(g_toggle, !a.blocked, true);
        Msg(g_main, msg, L"خطا", MB_OK | MB_ICONERROR);
        return;
    }
    a.blocked = !allow;
    LogLine(L"firewall: " + a.exePath + L" -> " + (a.blocked ? L"blocked" : L"allowed"));
    UpdateStatus(L"«" + a.name + L"»: " + (a.blocked ? L"دسترسی اینترنت مسدود شد." : L"دسترسی اینترنت آزاد شد."));
    ListView_RedrawItems(g_list, 0, (int)g_view.size() - 1);
    UpdateDetails();
    UpdateStats();
}

static void OpenLocation()
{
    if (g_selectedApp < 0 || g_selectedApp >= (int)g_apps.size()) return;
    std::wstring target = !g_apps[g_selectedApp].exePath.empty()
                              ? g_apps[g_selectedApp].exePath
                              : g_apps[g_selectedApp].installLocation;
    if (target.empty()) return;
    DWORD attrs = GetFileAttributesW(target.c_str());
    if (attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY))
        ShellExecuteW(g_main, L"open", L"explorer.exe", (L"\"" + target + L"\"").c_str(), nullptr, SW_SHOWNORMAL);
    else
        ShellExecuteW(g_main, L"open", L"explorer.exe", (L"/select,\"" + target + L"\"").c_str(), nullptr, SW_SHOWNORMAL);
}

static void ChooseExe()
{
    if (g_selectedApp < 0 || g_selectedApp >= (int)g_apps.size()) return;
    AppInfo& a = g_apps[g_selectedApp];

    wchar_t buf[MAX_PATH * 2] = {};
    OPENFILENAMEW ofn;
    ZeroMemory(&ofn, sizeof(ofn));
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = g_main;
    ofn.lpstrFilter = L"برنامه‌ها (*.exe)\0*.exe\0همه فایل‌ها (*.*)\0*.*\0";
    ofn.lpstrFile = buf;
    ofn.nMaxFile = MAX_PATH * 2;
    ofn.Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_EXPLORER;
    ofn.lpstrTitle = L"انتخاب فایل اجرایی";
    if (!GetOpenFileNameW(&ofn)) return;
    a.exePath = buf;
    a.blocked = false;
    RebuildView();
}

// ---------------------------------------------------------------------------
// Scan lifecycle
// ---------------------------------------------------------------------------
static void CleanupIcons()
{
    for (auto& s : g_iconCache)
        if (s.icon) DestroyIcon(s.icon);
    g_iconCache.clear();
    for (auto& a : g_apps) { a.hIcon = nullptr; a.iconIndex = -1; }
    g_apps.clear();
    if (g_il) { ImageList_Destroy(g_il); g_il = nullptr; }
}

static DWORD WINAPI ScanThread(LPVOID param)
{
    HWND h = (HWND)param;
    std::vector<AppInfo>* apps = new std::vector<AppInfo>(ScanAll());
    PostMessageW(h, WM_APP_SCAN_DONE, (WPARAM)apps, 0);
    return 0;
}

static void StartScan(bool fromCache)
{
    if (g_scanning) return;
    g_scanning = true;
    EnableWindow(g_refresh, FALSE);
    if (fromCache) UpdateStatus(L"در حال اسکن مجدد سیستم…");
    else UpdateStatus(L"در حال اسکن سیستم…");
    CreateThread(nullptr, 0, ScanThread, (LPVOID)g_main, 0, nullptr);
}

static LRESULT CALLBACK MainWndProc(HWND h, UINT msg, WPARAM w, LPARAM l)
{
    switch (msg)
    {
    case WM_CREATE:
    {
        g_dpi = GetDpiForSystem();

        g_fTitle = CreateFontW(-MulDiv(17, g_dpi, 72), 0, 0, 0, FW_BOLD, 0, 0, 0, DEFAULT_CHARSET,
                               OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        g_fSub = CreateFontW(-MulDiv(11, g_dpi, 72), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        g_fBody = CreateFontW(-MulDiv(12, g_dpi, 72), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET,
                              OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        g_fTab = CreateFontW(-MulDiv(12, g_dpi, 72), 0, 0, 0, FW_SEMIBOLD, 0, 0, 0, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        g_fSmall = CreateFontW(-MulDiv(10, g_dpi, 72), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET,
                               OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");

        g_bBg = CreateSolidBrush(C_BG);
        g_bPanel = CreateSolidBrush(C_PANEL);
        g_bCard = CreateSolidBrush(C_CARD);

        // header
        g_logo = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_ICON, 0, 0, 0, 0, h, (HMENU)IDC_LOGO, g_hInst, nullptr);
        SendMessageW(g_logo, STM_SETICON, (WPARAM)LoadImageW(g_hInst, MAKEINTRESOURCEW(1), IMAGE_ICON, S(40), S(40), LR_DEFAULTCOLOR), 0);

        g_title = CreateWindowW(L"STATIC", L"کانکت وایفای", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_TITLE, g_hInst, nullptr);
        SendMessageW(g_title, WM_SETFONT, (WPARAM)g_fTitle, TRUE);

        g_subtitle = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_SUBTITLE, g_hInst, nullptr);
        SendMessageW(g_subtitle, WM_SETFONT, (WPARAM)g_fSub, TRUE);

        g_refresh = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_REFRESH, g_hInst, nullptr);
        PillSetButtonStyle(g_refresh);
        PillSetText(g_refresh, L"بروزرسانی");

        g_licBtn = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_LICENSE, g_hInst, nullptr);
        PillSetButtonStyle(g_licBtn);

        g_tabGames = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_TAB_GAMES, g_hInst, nullptr);
        g_tabPrograms = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_TAB_PROGRAMS, g_hInst, nullptr);

        g_search = CreateWindowExW(0, L"EDIT", L"", WS_CHILD | WS_VISIBLE | WS_TABSTOP | ES_AUTOHSCROLL | ES_RIGHT, 0, 0, 0, 0, h, (HMENU)IDC_SEARCH, g_hInst, nullptr);
        SendMessageW(g_search, WM_SETFONT, (WPARAM)g_fBody, TRUE);
        SendMessageW(g_search, EM_SETCUEBANNER, TRUE, (LPARAM)L"جستجو…");

        g_list = CreateWindowExW(WS_EX_CLIENTEDGE | WS_EX_LAYOUTRTL, WC_LISTVIEWW, L"",
                                 WS_CHILD | WS_VISIBLE | WS_TABSTOP | LVS_REPORT | LVS_OWNERDATA |
                                 LVS_SINGLESEL | LVS_SHOWSELALWAYS,
                                 0, 0, 0, 0, h, (HMENU)IDC_LIST, g_hInst, nullptr);
        ListView_SetExtendedListViewStyle(g_list, LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER);
        ListView_SetBkColor(g_list, C_CARD);
        ListView_SetTextBkColor(g_list, C_CARD);
        ListView_SetTextColor(g_list, C_TEXT);
        SendMessageW(g_list, WM_SETFONT, (WPARAM)g_fBody, TRUE);

        g_il = ImageList_Create(S(24), S(24), ILC_COLOR32, 4, 64);
        SendMessageW(g_list, LVM_SETIMAGELIST, LVSIL_SMALL, (LPARAM)g_il);

        LVCOLUMNW col;
        ZeroMemory(&col, sizeof(col));
        col.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_FMT;
        col.fmt = LVCFMT_RIGHT;
        col.pszText = (LPWSTR)L"نام";
        col.cx = S(600);
        ListView_InsertColumn(g_list, 0, &col);
        col.cx = S(120);
        col.pszText = (LPWSTR)L"منبع";
        ListView_InsertColumn(g_list, 1, &col);
        col.cx = S(120);
        col.pszText = (LPWSTR)L"وضعیت";
        ListView_InsertColumn(g_list, 2, &col);

        // details panel
        g_icon = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_ICON, 0, 0, 0, 0, h, (HMENU)IDC_APPICON, g_hInst, nullptr);
        g_name = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_NAME, g_hInst, nullptr);
        SendMessageW(g_name, WM_SETFONT, (WPARAM)g_fBody, TRUE);
        g_meta = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_META, g_hInst, nullptr);
        SendMessageW(g_meta, WM_SETFONT, (WPARAM)g_fSmall, TRUE);
        g_state = CreateWindowW(L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_CENTER | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_STATE, g_hInst, nullptr);
        SendMessageW(g_state, WM_SETFONT, (WPARAM)g_fBody, TRUE);

        g_toggle = CreateWindowW(TOGGLE_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_TOGGLE, g_hInst, nullptr);

        g_btnOpen = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_BTN_OPEN, g_hInst, nullptr);
        PillSetButtonStyle(g_btnOpen);
        PillSetText(g_btnOpen, L"باز کردن محل نصب");
        g_btnChoose = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_BTN_CHOOSE, g_hInst, nullptr);
        PillSetButtonStyle(g_btnChoose);
        PillSetText(g_btnChoose, L"انتخاب فایل اجرایی");

        g_status = CreateWindowW(L"STATIC", L"در حال آماده‌سازی…", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_STATUS, g_hInst, nullptr);
        SendMessageW(g_status, WM_SETFONT, (WPARAM)g_fSmall, TRUE);

        PillSetSelected(g_tabGames, true);
        PillSetText(g_tabGames, L"بازی‌ها");
        PillSetText(g_tabPrograms, L"برنامه‌ها");

        LicenseLoad();
        UpdateLicenseUi();

        // fast startup: show cached results immediately, then refresh in background
        g_apps = LoadCache();
        Layout(h);
        RebuildView();
        StartScan(g_apps.empty() ? false : true);

        if (g_eval)
            PostMessageW(h, WM_APP_SHOW_LICENSE, 0, 0);

        LogLine(L"app started; eval=" + std::wstring(g_eval ? L"1" : L"0"));
        return 0;
    }

    case WM_APP_SHOW_LICENSE:
        if (RunLicenseDialog(h)) UpdateLicenseUi();
        return 0;

    case WM_SIZE:
        Layout(h);
        return 0;

    case WM_DPICHANGED:
        g_dpi = HIWORD(w);
        Layout(h);
        return 0;

    case WM_APP_SCAN_DONE:
    {
        std::vector<AppInfo>* apps = (std::vector<AppInfo>*)w;
        CleanupIcons();
        g_apps = std::move(*apps);
        delete apps;

        g_il = ImageList_Create(S(24), S(24), ILC_COLOR32, 4, 64);
        SendMessageW(g_list, LVM_SETIMAGELIST, LVSIL_SMALL, (LPARAM)g_il);

        UpdateStatus(L"در حال بررسی فایروال ویندوز…");
        std::set<std::wstring> blocked = FirewallGetBlockedPaths();
        for (auto& a : g_apps)
            if (!a.exePath.empty()) a.blocked = blocked.count(wlower(a.exePath)) != 0;

        SaveCache(g_apps);
        g_scanning = false;
        EnableWindow(g_refresh, TRUE);
        RebuildView();
        LogLine(L"scan done; total=" + std::to_wstring(g_apps.size()));
        return 0;
    }

    case WM_COMMAND:
    {
        int id = LOWORD(w);
        switch (id)
        {
        case IDC_REFRESH: StartScan(false); return 0;
        case IDC_LICENSE:
            if (RunLicenseDialog(h)) UpdateLicenseUi();
            return 0;
        case IDC_TAB_GAMES:
            PillSetSelected(g_tabGames, true);
            PillSetSelected(g_tabPrograms, false);
            g_cat = 0;
            RebuildView();
            return 0;
        case IDC_TAB_PROGRAMS:
            PillSetSelected(g_tabGames, false);
            PillSetSelected(g_tabPrograms, true);
            g_cat = 1;
            RebuildView();
            return 0;
        case IDC_TOGGLE: ApplyToggle(); return 0;
        case IDC_BTN_OPEN: OpenLocation(); return 0;
        case IDC_BTN_CHOOSE: ChooseExe(); return 0;
        case IDC_SEARCH:
            if (HIWORD(w) == EN_CHANGE) RebuildView();
            return 0;
        }
        return 0;
    }

    case WM_NOTIFY:
    {
        NMHDR* nm = (NMHDR*)l;
        if (nm->idFrom != IDC_LIST) return 0;

        if (nm->code == LVN_ITEMCHANGED)
        {
            NMLISTVIEW* nmlv = (NMLISTVIEW*)nm;
            if (nmlv->uNewState & LVIS_SELECTED) UpdateDetails();
            return 0;
        }
        if (nm->code == LVN_GETDISPINFO)
        {
            NMLVDISPINFOW* di = (NMLVDISPINFOW*)l;
            int row = di->item.iItem;
            if (row < 0 || row >= (int)g_view.size()) return 0;
            int ai = g_view[row];
            if (ai < 0 || ai >= (int)g_apps.size()) return 0;
            AppInfo& a = g_apps[ai];

            if (di->item.mask & LVIF_TEXT)
            {
                switch (di->item.iSubItem)
                {
                case 0: lstrcpynW(di->item.pszText, a.name.c_str(), di->item.cchTextMax); break;
                case 1: lstrcpynW(di->item.pszText, a.source.c_str(), di->item.cchTextMax); break;
                case 2: lstrcpynW(di->item.pszText, a.blocked ? L"مسدود" : L"مجاز", di->item.cchTextMax); break;
                }
            }
            if (di->item.mask & LVIF_IMAGE)
            {
                if (a.iconIndex < 0 && !a.exePath.empty())
                {
                    LoadIconFor(a);
                    a.iconIndex = ImageList_AddIcon(g_il, a.hIcon);
                }
                di->item.iImage = a.iconIndex;
            }
            return 0;
        }
        if (nm->code == LVN_ODCACHEHINT)
        {
            NMLVCACHEHINT* hint = (NMLVCACHEHINT*)nm;
            int from = hint->iFrom, to = hint->iTo;
            if (from < 0) from = 0;
            if (to >= (int)g_view.size()) to = (int)g_view.size() - 1;
            for (int r = from; r <= to && r < (int)g_view.size(); r++)
            {
                int ai = g_view[r];
                if (ai < 0 || ai >= (int)g_apps.size()) continue;
                AppInfo& a = g_apps[ai];
                if (a.iconIndex < 0 && !a.exePath.empty())
                {
                    LoadIconFor(a);
                    a.iconIndex = ImageList_AddIcon(g_il, a.hIcon);
                }
            }
            return 0;
        }
        return 0;
    }

    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLOREDIT:
    case WM_CTLCOLORLISTBOX:
    {
        HDC dc = (HDC)w;
        HWND ctl = (HWND)l;
        int id = GetDlgCtrlID(ctl);
        SetBkMode(dc, TRANSPARENT);
        if (msg == WM_CTLCOLORLISTBOX)
        {
            SetTextColor(dc, C_TEXT);
            return (LRESULT)g_bCard;
        }
        if (msg == WM_CTLCOLOREDIT)
        {
            SetTextColor(dc, C_TEXT);
            SetBkColor(dc, C_CARD);
            return (LRESULT)g_bCard;
        }
        SetTextColor(dc, id == IDC_STATUS || id == IDC_META || id == IDC_STATE || id == IDC_SUBTITLE ? C_SECOND : C_TEXT);
        SetBkColor(dc, C_BG);
        return (LRESULT)g_bBg;
    }

    case WM_ERASEBKGND:
    {
        RECT rc; GetClientRect(h, &rc);
        FillRect((HDC)w, &rc, g_bBg);
        return 1;
    }

    case WM_PAINT:
    {
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(h, &ps);

        int y = g_panelRect.top - S(2);
        HPEN pen = CreatePen(PS_SOLID, 1, C_BORDER);
        HGDIOBJ old = SelectObject(dc, pen);
        MoveToEx(dc, g_panelRect.left, y, nullptr);
        LineTo(dc, g_panelRect.right, y);
        SelectObject(dc, old);
        DeleteObject(pen);

        EndPaint(h, &ps);
        return 0;
    }

    case WM_DESTROY:
        CleanupIcons();
        if (g_fTitle) DeleteObject(g_fTitle);
        if (g_fSub) DeleteObject(g_fSub);
        if (g_fBody) DeleteObject(g_fBody);
        if (g_fTab) DeleteObject(g_fTab);
        if (g_fSmall) DeleteObject(g_fSmall);
        if (g_bBg) DeleteObject(g_bBg);
        if (g_bPanel) DeleteObject(g_bPanel);
        if (g_bCard) DeleteObject(g_bCard);
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(h, msg, w, l);
}

// ---------------------------------------------------------------------------
// Entry point
// ---------------------------------------------------------------------------
int WINAPI wWinMain(HINSTANCE hInst, HINSTANCE, PWSTR, int)
{
    g_hInst = hInst;

    // elevated helper path (no window, no console)
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv)
    {
        for (int i = 1; i < argc; i++)
            if (!lstrcmpW(argv[i], L"--apply-pending"))
            {
                LocalFree(argv);
                return ApplyPendingElevated();
            }
        LocalFree(argv);
    }

    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    INITCOMMONCONTROLSEX icc;
    icc.dwSize = sizeof(icc);
    icc.dwICC = ICC_LISTVIEW_CLASSES | ICC_STANDARD_CLASSES;
    InitCommonControlsEx(&icc);

    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    g_dpi = GetDpiForSystem();

    WNDCLASSEXW wc;
    ZeroMemory(&wc, sizeof(wc));
    wc.cbSize = sizeof(wc);
    wc.hInstance = hInst;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);

    wc.lpfnWndProc = PillWndProc;
    wc.lpszClassName = PILL_CLASS;
    RegisterClassExW(&wc);

    wc.lpfnWndProc = ToggleWndProc;
    wc.lpszClassName = TOGGLE_CLASS;
    RegisterClassExW(&wc);

    wc.lpfnWndProc = LicWndProc;
    wc.lpszClassName = LIC_CLASS;
    RegisterClassExW(&wc);

    wc.lpfnWndProc = MainWndProc;
    wc.lpszClassName = MAIN_CLASS;
    wc.hIcon = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    wc.hIconSm = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    RegisterClassExW(&wc);

    g_main = CreateWindowExW(0, MAIN_CLASS, L"کانکت وایفای", WS_OVERLAPPEDWINDOW,
                             CW_USEDEFAULT, CW_USEDEFAULT, S(1160), S(780),
                             nullptr, nullptr, hInst, nullptr);
    if (!g_main) { CoUninitialize(); return 1; }

    ShowWindow(g_main, SW_SHOW);
    UpdateWindow(g_main);

    MSG m;
    while (GetMessageW(&m, nullptr, 0, 0))
    {
        TranslateMessage(&m);
        DispatchMessageW(&m);
    }

    CoUninitialize();
    return (int)m.wParam;
}
