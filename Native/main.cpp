// Arena Game Manager — native Win32 application (no .NET, no console window).
// Scans installed programs & games, lists them in two sections, and controls
// per-app internet access through the Windows Firewall COM API (never via cmd).

#define WINVER 0x0A00
#define _WIN32_WINNT 0x0A00
#define NTDDI_VERSION 0x0A000003 // Windows 10 RS2 (1703) — for PerMonitorV2 DPI APIs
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

// ---------------------------------------------------------------------------
// IDs & constants
// ---------------------------------------------------------------------------
enum {
    IDC_REFRESH = 100,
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
};

#define WM_APP_SCAN_DONE (WM_APP + 1)

#define MAIN_CLASS   L"ArenaGMMainWnd"
#define PILL_CLASS   L"ArenaGMPillTab"
#define TOGGLE_CLASS L"ArenaGMToggle"

struct AppInfo
{
    std::wstring name, publisher, version, installLocation, exePath, source;
    bool isGame = false;
    bool blocked = false;
    HICON hIcon = nullptr;
    int iconIndex = -1;
};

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
static COLORREF C_BADGE   = RGB(0x0B, 0x11, 0x1C);

static HFONT g_fTitle = nullptr;
static HFONT g_fSub   = nullptr;
static HFONT g_fBody  = nullptr;
static HFONT g_fTab   = nullptr;
static HFONT g_fSmall = nullptr;

static HBRUSH g_bBg = nullptr;
static HBRUSH g_bPanel = nullptr;
static HBRUSH g_bCard = nullptr;

static HIMAGELIST g_il = nullptr;

static HWND g_main, g_list, g_search, g_toggle, g_refresh;
static HWND g_icon, g_name, g_meta, g_state, g_status;
static HWND g_tabGames, g_tabPrograms, g_btnOpen, g_btnChoose;
static HWND g_logo, g_title, g_subtitle;
static RECT g_panelRect;

static int g_cat = 0; // 0 = games, 1 = programs
static int g_selected = -1; // index into g_apps
static bool g_scanning = false;
static std::vector<AppInfo> g_apps;

// ---------------------------------------------------------------------------
// Small utilities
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
    return L"AGM_" + std::wstring(buf);
}

// Extract a "key" "value" pair from VDF-like text.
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

// Extract "key": "value" from JSON-like text.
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

static std::wstring ReadValueStr(HKEY k, const wchar_t* name)
{
    wchar_t buf[1024];
    DWORD sz = sizeof(buf);
    DWORD type = 0;
    if (RegQueryValueExW(k, name, nullptr, &type, (LPBYTE)buf, &sz) == ERROR_SUCCESS &&
        (type == REG_SZ || type == REG_EXPAND_SZ))
        return std::wstring(buf);
    return L"";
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

// "C:\path\app.exe",0  ->  C:\path\app.exe
static std::wstring ParseDisplayIcon(const std::wstring& icon)
{
    std::wstring s = wtrim(icon);
    if (s.empty()) return L"";
    if (s[0] == L'"')
    {
        size_t e = s.find(L'"', 1);
        if (e != std::wstring::npos) return s.substr(1, e - 1);
    }
    size_t comma = s.find(L',');
    return comma == std::wstring::npos ? s : s.substr(0, comma);
}

static int Msg(HWND h, const std::wstring& text, const std::wstring& title, UINT flags)
{
    return MessageBoxW(h, text.c_str(), title.c_str(), flags | MB_RTLREADING | MB_RIGHT);
}

// ---------------------------------------------------------------------------
// Scanning
// ---------------------------------------------------------------------------
static const wchar_t* const kGamePublishers[] = {
    L"valve", L"steam", L"epic games", L"ubisoft", L"electronic arts", L"ea sports",
    L"activision", L"blizzard", L"bethesda", L"rockstar", L"take-two", L"2k", L"square enix",
    L"capcom", L"sega", L"bandai namco", L"konami", L"koei tecmo", L"cd projekt", L"cdprojekt",
    L"paradox", L"wargaming", L"riot games", L"mojang", L"xbox game studios", L"microsoft studios",
    L"gog.com", L"gog", L"devolver", L"team17", L"focus", L"thq", L"gearbox", L"bungie",
    L"505 games", L"warner bros. games", L"warner brothers", L"nintendo", L"ncsoft", L"nexon"
};

static bool LooksLikeGame(const AppInfo& a)
{
    std::wstring pub = wlower(a.publisher);
    for (const wchar_t* p : kGamePublishers)
        if (pub.find(p) != std::wstring::npos) return true;

    std::wstring path = wlower(a.exePath.empty() ? a.installLocation : a.exePath);
    if (path.find(L"steamapps\\common") != std::wstring::npos) return true;
    if (path.find(L"epic games") != std::wstring::npos) return true;
    return false;
}

static void ScanUninstallKey(HKEY root, const wchar_t* sub, std::vector<AppInfo>& apps)
{
    HKEY base;
    if (RegOpenKeyExW(root, sub, 0, KEY_READ, &base) != ERROR_SUCCESS) return;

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
            a.name = wtrim(ReadValueStr(k, L"DisplayName"));
            if (!a.name.empty() && ReadValueDword(k, L"SystemComponent") == 0 &&
                wtrim(ReadValueStr(k, L"ParentKeyName")).empty())
            {
                a.publisher = wtrim(ReadValueStr(k, L"Publisher"));
                a.version = wtrim(ReadValueStr(k, L"DisplayVersion"));
                a.installLocation = wtrim(ReadValueStr(k, L"InstallLocation"));
                a.exePath = ParseDisplayIcon(ReadValueStr(k, L"DisplayIcon"));
                a.source = L"رجیستری";
                apps.push_back(std::move(a));
            }
            RegCloseKey(k);
        }
    }
    RegCloseKey(base);
}

static std::wstring FindMainExe(const std::wstring& dir, const std::wstring& appName)
{
    if (dir.empty() || GetFileAttributesW(dir.c_str()) == INVALID_FILE_ATTRIBUTES) return L"";

    std::wstring pattern = dir + L"\\*.exe";
    std::vector<std::wstring> top, all;

    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h != INVALID_HANDLE_VALUE)
    {
        do {
            if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY))
                top.push_back(dir + L"\\" + fd.cFileName);
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }

    std::vector<std::wstring>* pool = &top;
    if (top.empty())
    {
        std::wstring deep = dir + L"\\*";
        HANDLE hd = FindFirstFileW(deep.c_str(), &fd);
        if (hd != INVALID_HANDLE_VALUE)
        {
            do {
                if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && wcscmp(fd.cFileName, L".") &&
                    wcscmp(fd.cFileName, L".."))
                {
                    std::wstring sub = dir + L"\\" + fd.cFileName + L"\\*.exe";
                    HANDLE hs = FindFirstFileW(sub.c_str(), &fd);
                    if (hs != INVALID_HANDLE_VALUE)
                    {
                        do {
                            if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY))
                                all.push_back(dir + L"\\" + fd.cFileName);
                            if (all.size() >= 400) break;
                        } while (FindNextFileW(hs, &fd));
                        FindClose(hs);
                    }
                }
                if (all.size() >= 400) break;
            } while (FindNextFileW(hd, &fd));
            FindClose(hd);
        }
        pool = &all;
    }

    if (pool->empty()) return L"";
    if (pool->size() == 1) return (*pool)[0];

    std::wstring key = wlower(appName);
    auto score = [&](const std::wstring& exe) -> int {
        std::wstring n = wlower(exe);
        size_t slash = n.find_last_of(L'\\');
        std::wstring base = slash == std::wstring::npos ? n : n.substr(slash + 1);
        base = base.substr(0, base.find_last_of(L'.'));
        if (base == key) return 1000;
        if (base.find(key) != std::wstring::npos) return 100;
        if (key.find(base) != std::wstring::npos && base.size() >= 3) return 90;
        return 50;
    };

    return *std::max_element(pool->begin(), pool->end(),
        [&](const std::wstring& a, const std::wstring& b) { return score(a) < score(b); });
}

static std::wstring FindSteamPath()
{
    std::wstring p = RegReadStr(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath");
    if (p.empty()) p = RegReadStr(HKEY_LOCAL_MACHINE, L"SOFTWARE\\WOW6432Node\\Valve\\Steam", L"SteamPath");
    if (p.empty()) p = RegReadStr(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Valve\\Steam", L"SteamPath");
    if (p.empty())
    {
        wchar_t buf[MAX_PATH];
        if (SUCCEEDED(SHGetFolderPathW(nullptr, CSIDL_PROGRAM_FILESX86, nullptr, 0, buf)))
        {
            p = std::wstring(buf) + L"\\Steam";
            if (GetFileAttributesW(p.c_str()) == INVALID_FILE_ATTRIBUTES) p.clear();
        }
    }
    return p;
}

static std::wstring ReadFileText(const std::wstring& path)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                           OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return L"";
    DWORD sz = GetFileSize(h, nullptr);
    if (sz == 0 || sz == INVALID_FILE_SIZE || sz > (32u << 20)) { CloseHandle(h); return L""; }

    std::vector<char> buf(sz);
    DWORD read = 0;
    if (!ReadFile(h, buf.data(), sz, &read, nullptr) || read == 0) { CloseHandle(h); return L""; }
    CloseHandle(h);

    // Steam VDF / Epic manifests are UTF-8 → convert to UTF-16
    int len = MultiByteToWideChar(CP_UTF8, 0, buf.data(), (int)read, nullptr, 0);
    if (len <= 0) return L"";
    std::wstring out(len, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, buf.data(), (int)read, &out[0], len);
    return out;
}

static std::wstring GetEditText(HWND h)
{
    int len = GetWindowTextLengthW(h);
    if (len <= 0) return L"";
    std::wstring s(len, L'\0');
    GetWindowTextW(h, &s[0], len + 1);
    return s;
}

static void ScanSteam(std::vector<AppInfo>& apps, std::set<std::wstring>& steamCommon)
{
    std::wstring steamPath = FindSteamPath();
    if (steamPath.empty()) return;

    std::vector<std::wstring> libs = { steamPath + L"\\steamapps" };

    std::wstring vdfPath = steamPath + L"\\steamapps\\libraryfolders.vdf";
    std::wstring vdf = ReadFileText(vdfPath);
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

        std::wstring pattern = lib + L"\\appmanifest_*.acf";
        WIN32_FIND_DATAW fd;
        HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
        if (h == INVALID_HANDLE_VALUE) continue;
        do {
            std::wstring manifest = lib + L"\\" + fd.cFileName;
            std::wstring content = ReadFileText(manifest);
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
            steamCommon.insert(wlower(install));
            apps.push_back(std::move(a));
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
}

static void ScanEpic(std::vector<AppInfo>& apps, std::set<std::wstring>& epicLocations)
{
    wchar_t common[MAX_PATH];
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_COMMON_APPDATA, nullptr, 0, common))) return;
    std::wstring dir = std::wstring(common) + L"\\Epic\\EpicGamesLauncher\\Data\\Manifests";
    if (GetFileAttributesW(dir.c_str()) == INVALID_FILE_ATTRIBUTES) return;

    std::wstring pattern = dir + L"\\*.item";
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        std::wstring content = ReadFileText(dir + L"\\" + fd.cFileName);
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
        epicLocations.insert(wlower(install));
        apps.push_back(std::move(a));
    } while (FindNextFileW(h, &fd));
    FindClose(h);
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

static std::vector<AppInfo> ScanApps()
{
    std::vector<AppInfo> apps;
    std::set<std::wstring> steamCommon, epicLocations;

    ScanSteam(apps, steamCommon);
    ScanEpic(apps, epicLocations);

    ScanUninstallKey(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", apps);
    ScanUninstallKey(HKEY_LOCAL_MACHINE, L"SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", apps);
    ScanUninstallKey(HKEY_CURRENT_USER, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", apps);

    for (auto& a : apps)
    {
        if (!a.isGame)
        {
            std::wstring path = wlower(a.exePath.empty() ? a.installLocation : a.exePath);
            bool underSteam = false, underEpic = false;
            for (const auto& s : steamCommon)
                if (!s.empty() && path.find(s) != std::wstring::npos) { underSteam = true; break; }
            for (const auto& e : epicLocations)
                if (!e.empty() && path.find(e) != std::wstring::npos) { underEpic = true; break; }
            a.isGame = underSteam || underEpic || LooksLikeGame(a);
        }
    }

    Dedupe(apps);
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
                if (DispGetString(item.pdispVal, L"Name", nm) && nm.compare(0, 4, L"AGM_") == 0)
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

static bool FirewallIsBlocked(const std::wstring& exe)
{
    if (exe.empty()) return false;
    IDispatch* policy = CreatePolicy();
    if (!policy) return false;
    IDispatch* rules = DispGetDispatch(policy, L"Rules");
    policy->Release();
    if (!rules) return false;

    std::wstring name = RuleName(exe);
    VARIANT a; VariantInit(&a);
    a.vt = VT_BSTR; a.bstrVal = SysAllocString(name.c_str());
    VARIANT ret; VariantInit(&ret);
    bool blocked = false;
    if (SUCCEEDED(DispCall(rules, L"Item", &a, 1, &ret)) && ret.vt == VT_DISPATCH && ret.pdispVal)
    {
        DispGetBool(ret.pdispVal, L"Enabled", blocked);
        ret.pdispVal->Release();
    }
    VariantClear(&a);
    rules->Release();
    return blocked;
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

    // remove any existing rule with this name first
    VARIANT a; VariantInit(&a);
    a.vt = VT_BSTR; a.bstrVal = SysAllocString(name.c_str());
    DispCall(rules, L"Remove", &a, 1, nullptr);
    VariantClear(&a);

    if (blocked)
    {
        IDispatch* rule = CreateRule();
        if (!rule)
        {
            ok = false;
        }
        else
        {
            DispPutString(rule, L"Name", name);
            DispPutString(rule, L"Description", L"Arena Game Manager - block internet access");
            DispPutString(rule, L"ApplicationName", exe);
            DispPutLong(rule, L"Protocol", 256);      // ANY
            DispPutLong(rule, L"Action", 0);          // BLOCK
            DispPutLong(rule, L"Direction", 2);       // OUT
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
    int ar = GetRValue(a), ag = GetGValue(a), ab = GetBValue(a);
    int br = GetRValue(b), bg = GetGValue(b), bb = GetBValue(b);
    return RGB((int)(ar + (br - ar) * t), (int)(ag + (bg - ag) * t), (int)(ab + (bb - ab) * t));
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
        HWND parent = GetParent(h);
        int id = GetDlgCtrlID(h);
        SendMessageW(parent, WM_COMMAND, MAKEWPARAM(id, BN_CLICKED), (LPARAM)h);
        return 0;
    }
    case WM_PAINT:
    {
        auto* d = (PillData*)GetWindowLongPtrW(h, GWLP_USERDATA);
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(h, &ps);
        RECT rc; GetClientRect(h, &rc);

        BufferedDC buf;
        buf.Begin(h);
        RECT r = buf.rc;
        FillRect(buf.mem, &r, g_bBg);

        COLORREF bg = d && d->selected ? C_ACCENT : (d && d->hover ? C_CARDHOV : C_CARD);
        COLORREF bd = d && d->selected ? C_ACCENT : C_BORDER;
        DrawRoundRect(buf.mem, r, r.bottom, bg, 1, bd);

        COLORREF fg = d && d->isButton ? C_TEXT : (d && d->selected ? RGB(255, 255, 255) : C_SECOND);
        SetBkMode(buf.mem, TRANSPARENT);
        SetTextColor(buf.mem, fg);
        SelectObject(buf.mem, g_fTab);
        DrawTextW(buf.mem, d ? d->text.c_str() : L"", -1, &r, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_RTLREADING);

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
    double progress = 1.0; // 0 = off (blocked), 1 = on (allowed)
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
        auto* d = new ToggleData();
        SetWindowLongPtrW(h, GWLP_USERDATA, (LONG_PTR)d);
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
        RECT rc; GetClientRect(h, &rc);

        BufferedDC buf;
        buf.Begin(h);
        RECT r = buf.rc;
        FillRect(buf.mem, &r, g_bBg);

        double p = d ? d->progress : 1.0;
        int tw = r.right, th = r.bottom;
        int pad = S(3), thumb = th - 2 * pad;
        RECT track = { 0, 0, tw, th };
        COLORREF col = LerpColor(C_DANGER, C_ACCENT, p);
        DrawRoundRect(buf.mem, track, th, col, 1, C_BORDER);

        int travel = tw - thumb - 2 * pad;
        int cx = pad + (int)(travel * p);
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

static void UpdateStatus(const std::wstring& t) { if (g_status) SetText(g_status, t); }

static void Layout(HWND h)
{
    RECT rc;
    GetClientRect(h, &rc);
    int W = rc.right, H = rc.bottom;
    int M = S(24);

    // header
    MoveWindow(g_logo, W - M - S(46), M, S(46), S(46), TRUE);
    MoveWindow(g_title, W - M - S(46) - S(12) - S(560), M - S(2), S(560), S(30), TRUE);
    MoveWindow(g_subtitle, W - M - S(46) - S(12) - S(620), M + S(28), S(620), S(24), TRUE);
    MoveWindow(g_refresh, M, M + S(4), S(130), S(38), TRUE);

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

static void LoadAppIcon(AppInfo& a)
{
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
}

static void RebuildList()
{
    if (!g_list) return;
    ListView_DeleteAllItems(g_list);

    std::wstring filter = wlower(wtrim(GetEditText(g_search)));

    int idx = 0;
    for (size_t i = 0; i < g_apps.size(); i++)
    {
        AppInfo& a = g_apps[i];
        if ((a.isGame ? 0 : 1) != g_cat) continue;
        if (!filter.empty() &&
            wlower(a.name).find(filter) == std::wstring::npos &&
            wlower(a.publisher).find(filter) == std::wstring::npos)
            continue;

        if (!a.hIcon) LoadAppIcon(a);
        int img = -1;
        if (a.hIcon)
        {
            if (a.iconIndex < 0) a.iconIndex = ImageList_AddIcon(g_il, a.hIcon);
            img = a.iconIndex;
        }

        LVITEMW it;
        ZeroMemory(&it, sizeof(it));
        it.mask = LVIF_TEXT | LVIF_IMAGE | LVIF_PARAM;
        it.iItem = idx;
        it.iSubItem = 0;
        it.pszText = (LPWSTR)a.name.c_str();
        it.iImage = img;
        it.lParam = (LPARAM)i;
        ListView_InsertItem(g_list, &it);

        wchar_t sub[256];
        ListView_SetItemText(g_list, idx, 1, (LPWSTR)a.source.c_str());
        wsprintfW(sub, L"%s", a.blocked ? L"مسدود" : L"مجاز");
        ListView_SetItemText(g_list, idx, 2, sub);
        idx++;
    }

    int games = 0, programs = 0, blocked = 0;
    for (auto& a : g_apps) { if (a.isGame) games++; else programs++; if (a.blocked) blocked++; }

    PillSetText(g_tabGames, L"بازی‌ها  (" + std::to_wstring(games) + L")");
    PillSetText(g_tabPrograms, L"برنامه‌ها  (" + std::to_wstring(programs) + L")");
    UpdateStatus(std::to_wstring(games) + L" بازی و " + std::to_wstring(programs) +
                 L" برنامه پیدا شد  •  " + std::to_wstring(blocked) + L" مورد مسدود");
}

static void ReselectRow(int appIndex)
{
    int count = ListView_GetItemCount(g_list);
    for (int r = 0; r < count; r++)
    {
        LVITEMW it;
        ZeroMemory(&it, sizeof(it));
        it.mask = LVIF_PARAM;
        it.iItem = r;
        if (ListView_GetItem(g_list, &it) && (int)it.lParam == appIndex)
        {
            ListView_SetItemState(g_list, r, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
            return;
        }
    }
}

static void UpdateDetails()
{
    if (!g_list) return;
    int sel = ListView_GetNextItem(g_list, -1, LVNI_SELECTED);
    g_selected = -1;

    if (sel < 0)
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

    LVITEMW it;
    ZeroMemory(&it, sizeof(it));
    it.mask = LVIF_PARAM;
    it.iItem = sel;
    if (!ListView_GetItem(g_list, &it)) return;

    int i = (int)it.lParam;
    if (i < 0 || i >= (int)g_apps.size()) return;
    AppInfo& a = g_apps[i];
    g_selected = i;

    SetText(g_name, a.name);
    std::wstring meta = a.publisher;
    if (!a.version.empty()) meta += (meta.empty() ? L"" : L"  ·  ") + (L"نسخه " + a.version);
    std::wstring loc = !a.exePath.empty() ? a.exePath : a.installLocation;
    if (!loc.empty()) meta += (meta.empty() ? L"" : L"  ·  ") + loc;
    SetText(g_meta, meta);
    SetText(g_state, a.blocked ? L"مسدود" : L"مجاز");

    SendMessageW(g_icon, STM_SETICON, (WPARAM)(a.hIcon ? a.hIcon : nullptr), 0);

    ToggleSetOn(g_toggle, !a.blocked, false);
    EnableWindow(g_toggle, TRUE);
    EnableWindow(g_btnOpen, TRUE);
    EnableWindow(g_btnChoose, TRUE);
}

static void ApplyToggle()
{
    if (g_selected < 0 || g_selected >= (int)g_apps.size()) return;
    int sel = g_selected;
    AppInfo& a = g_apps[sel];

    bool allow = ToggleIsOn(g_toggle); // on = allowed, off = blocked

    if (allow && a.exePath.empty())
        return; // nothing to unblock

    if (!allow && a.exePath.empty())
    {
        int r = Msg(g_main, L"برای این برنامه فایل اجرایی مشخصی پیدا نشد.\nمی‌خواهید فایل اجرایی (exe) را به‌صورت دستی انتخاب کنید؟",
                    L"انتخاب فایل اجرایی", MB_YESNO | MB_ICONQUESTION);
        if (r != IDYES)
        {
            ToggleSetOn(g_toggle, true, true);
            a.blocked = false;
            RebuildList();
            ReselectRow(sel);
            return;
        }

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
        if (!GetOpenFileNameW(&ofn))
        {
            ToggleSetOn(g_toggle, true, true);
            a.blocked = false;
            RebuildList();
            ReselectRow(sel);
            return;
        }
        a.exePath = buf;
        SHFILEINFOW fi;
        ZeroMemory(&fi, sizeof(fi));
        if (SHGetFileInfoW(a.exePath.c_str(), 0, &fi, sizeof(fi), SHGFI_ICON | SHGFI_LARGEICON))
        {
            if (a.hIcon) DestroyIcon(a.hIcon);
            a.hIcon = fi.hIcon;
        }
    }

    bool ok = FirewallSetBlocked(a.exePath, !allow);
    if (!ok)
    {
        ToggleSetOn(g_toggle, !a.blocked, true); // revert to actual state
        Msg(g_main, L"خطا در اعمال قانون فایروال. مطمئن شوید برنامه با دسترسی مدیر اجرا شده است.",
            L"خطا", MB_OK | MB_ICONERROR);
    }
    else
    {
        a.blocked = !allow;
    }
    RebuildList();
    ReselectRow(sel);
    UpdateDetails();
    if (ok)
        UpdateStatus(L"«" + a.name + L"» → " + (a.blocked ? L"دسترسی اینترنت مسدود شد." : L"دسترسی اینترنت آزاد شد."));
}

static void OpenLocation()
{
    if (g_selected < 0 || g_selected >= (int)g_apps.size()) return;
    std::wstring target = !g_apps[g_selected].exePath.empty()
                              ? g_apps[g_selected].exePath
                              : g_apps[g_selected].installLocation;
    if (target.empty()) return;

    DWORD attrs = GetFileAttributesW(target.c_str());
    if (attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY))
    {
        ShellExecuteW(g_main, L"open", L"explorer.exe", (L"\"" + target + L"\"").c_str(), nullptr, SW_SHOWNORMAL);
    }
    else
    {
        ShellExecuteW(g_main, L"open", L"explorer.exe", (L"/select,\"" + target + L"\"").c_str(), nullptr, SW_SHOWNORMAL);
    }
}

static void ChooseExe()
{
    if (g_selected < 0 || g_selected >= (int)g_apps.size()) return;
    int sel = g_selected;
    AppInfo& a = g_apps[sel];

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
    a.blocked = FirewallIsBlocked(a.exePath);
    SHFILEINFOW fi;
    ZeroMemory(&fi, sizeof(fi));
    if (SHGetFileInfoW(a.exePath.c_str(), 0, &fi, sizeof(fi), SHGFI_ICON | SHGFI_LARGEICON))
    {
        if (a.hIcon) DestroyIcon(a.hIcon);
        a.hIcon = fi.hIcon;
    }
    RebuildList();
    ReselectRow(sel);
    UpdateDetails();
}

static DWORD WINAPI ScanThread(LPVOID param)
{
    HWND h = (HWND)param;
    std::vector<AppInfo>* apps = new std::vector<AppInfo>(ScanApps());
    PostMessageW(h, WM_APP_SCAN_DONE, (WPARAM)apps, 0);
    return 0;
}

static void StartScan()
{
    if (g_scanning) return;
    g_scanning = true;
    EnableWindow(g_refresh, FALSE);
    UpdateStatus(L"در حال اسکن سیستم…");
    CreateThread(nullptr, 0, ScanThread, (LPVOID)g_main, 0, nullptr);
}

static void CleanupIcons()
{
    for (auto& a : g_apps)
        if (a.hIcon) { DestroyIcon(a.hIcon); a.hIcon = nullptr; }
    g_apps.clear();
    if (g_il) { ImageList_Destroy(g_il); g_il = nullptr; }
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

        g_title = CreateWindowW(L"STATIC", L"Arena Game Manager", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_TITLE, g_hInst, nullptr);
        SendMessageW(g_title, WM_SETFONT, (WPARAM)g_fTitle, TRUE);

        g_subtitle = CreateWindowW(L"STATIC", L"بازی‌ها و برنامه‌های نصب‌شده را ببین و دسترسی اینترنت هرکدام را کنترل کن", WS_CHILD | WS_VISIBLE | SS_RIGHT | SS_NOPREFIX, 0, 0, 0, 0, h, (HMENU)IDC_SUBTITLE, g_hInst, nullptr);
        SendMessageW(g_subtitle, WM_SETFONT, (WPARAM)g_fSub, TRUE);

        g_refresh = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_REFRESH, g_hInst, nullptr);
        PillSetButtonStyle(g_refresh);
        PillSetText(g_refresh, L"بروزرسانی");

        g_tabGames = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_TAB_GAMES, g_hInst, nullptr);
        g_tabPrograms = CreateWindowW(PILL_CLASS, L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, h, (HMENU)IDC_TAB_PROGRAMS, g_hInst, nullptr);

        g_search = CreateWindowExW(0, L"EDIT", L"", WS_CHILD | WS_VISIBLE | WS_TABSTOP | ES_AUTOHSCROLL | ES_RIGHT, 0, 0, 0, 0, h, (HMENU)IDC_SEARCH, g_hInst, nullptr);
        SendMessageW(g_search, WM_SETFONT, (WPARAM)g_fBody, TRUE);
        SendMessageW(g_search, EM_SETCUEBANNER, TRUE, (LPARAM)L"جستجو…");

        g_list = CreateWindowExW(WS_EX_CLIENTEDGE | WS_EX_LAYOUTRTL, WC_LISTVIEWW, L"",
                                 WS_CHILD | WS_VISIBLE | WS_TABSTOP | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS,
                                 0, 0, 0, 0, h, (HMENU)IDC_LIST, g_hInst, nullptr);
        ListView_SetExtendedListViewStyle(g_list, LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER | LVS_EX_LABELTIP);
        ListView_SetBkColor(g_list, C_CARD);
        ListView_SetTextBkColor(g_list, C_CARD);
        ListView_SetTextColor(g_list, C_TEXT);
        SendMessageW(g_list, WM_SETFONT, (WPARAM)g_fBody, TRUE);

        g_il = ImageList_Create(S(32), S(32), ILC_COLOR32, 0, 256);
        SendMessageW(g_list, LVM_SETIMAGELIST, LVSIL_SMALL, (LPARAM)g_il);

        LVCOLUMNW col;
        ZeroMemory(&col, sizeof(col));
        col.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_FMT;
        col.fmt = LVCFMT_RIGHT;
        col.pszText = (LPWSTR)L"نام";
        col.cx = S(560);
        ListView_InsertColumn(g_list, 0, &col);
        col.cx = S(110);
        col.pszText = (LPWSTR)L"منبع";
        ListView_InsertColumn(g_list, 1, &col);
        col.cx = S(110);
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

        Layout(h);
        UpdateDetails();
        StartScan();
        return 0;
    }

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

        g_il = ImageList_Create(S(32), S(32), ILC_COLOR32, 0, 256);
        SendMessageW(g_list, LVM_SETIMAGELIST, LVSIL_SMALL, (LPARAM)g_il);

        UpdateStatus(L"در حال بررسی فایروال ویندوز…");
        std::set<std::wstring> blocked = FirewallGetBlockedPaths();
        for (auto& a : g_apps)
            if (!a.exePath.empty()) a.blocked = blocked.count(wlower(a.exePath)) != 0;

        g_scanning = false;
        EnableWindow(g_refresh, TRUE);
        g_selected = -1;
        RebuildList();
        UpdateDetails();
        return 0;
    }

    case WM_COMMAND:
    {
        int id = LOWORD(w);
        switch (id)
        {
        case IDC_REFRESH: StartScan(); return 0;
        case IDC_TAB_GAMES:
            PillSetSelected(g_tabGames, true);
            PillSetSelected(g_tabPrograms, false);
            g_cat = 0;
            RebuildList();
            return 0;
        case IDC_TAB_PROGRAMS:
            PillSetSelected(g_tabGames, false);
            PillSetSelected(g_tabPrograms, true);
            g_cat = 1;
            RebuildList();
            return 0;
        case IDC_TOGGLE: ApplyToggle(); return 0;
        case IDC_BTN_OPEN: OpenLocation(); return 0;
        case IDC_BTN_CHOOSE: ChooseExe(); return 0;
        case IDC_SEARCH:
            if (HIWORD(w) == EN_CHANGE) RebuildList();
            return 0;
        }
        return 0;
    }

    case WM_NOTIFY:
    {
        NMHDR* nm = (NMHDR*)l;
        if (nm->idFrom == IDC_LIST && nm->code == LVN_ITEMCHANGED)
        {
            NMLISTVIEW* nmlv = (NMLISTVIEW*)nm;
            if (nmlv->uNewState & LVIS_SELECTED) UpdateDetails();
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
        // statics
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

        // hairline separator above the details panel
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

    wc.lpfnWndProc = MainWndProc;
    wc.lpszClassName = MAIN_CLASS;
    wc.hIcon = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    wc.hIconSm = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    RegisterClassExW(&wc);

    g_main = CreateWindowExW(0, MAIN_CLASS, L"Arena Game Manager", WS_OVERLAPPEDWINDOW,
                             CW_USEDEFAULT, CW_USEDEFAULT, S(1120), S(760),
                             nullptr, nullptr, hInst, nullptr);
    if (!g_main) return 1;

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
