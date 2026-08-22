// کانکت وایفای — نصب‌کننده (Setup/Bootstrapper)
// موقع اجرا: پیش‌نیازها را بررسی و در صورت نبودن برطرف می‌کند، برنامه را
// در پوشه‌ی کاربر نصب می‌کند، میان‌بر می‌سازد و در نهایت برنامه را اجرا می‌کند.

#define WINVER 0x0A00
#define _WIN32_WINNT 0x0A00
#define NTDDI_VERSION 0x0A000003
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS

#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <objbase.h>
#include <objidl.h>

#include <string>
#include <cstdio>

#define SETUP_CLASS L"ConnectWifiSetupWnd"
#define IDR_PAYLOAD 101

// ---------------------------------------------------------------------------
// Globals
// ---------------------------------------------------------------------------
static HINSTANCE g_hInst;
static HWND g_main;
static HWND g_label;
static HFONT g_font;
static int g_step = 0;
static bool g_done = false;
static std::wstring g_installDir;
static std::wstring g_installedExe;

static COLORREF C_BG     = RGB(0x0E, 0x15, 0x22);
static COLORREF C_PANEL  = RGB(0x12, 0x1B, 0x2A);
static COLORREF C_TEXT   = RGB(0xE7, 0xEC, 0xF5);
static COLORREF C_SECOND = RGB(0x8B, 0x97, 0xAB);
static COLORREF C_BORDER = RGB(0x25, 0x30, 0x47);

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------
static void SetLabel(const std::wstring& t)
{
    if (g_label) SetWindowTextW(g_label, t.c_str());
}

static std::wstring GetFolder(int csidl)
{
    wchar_t buf[MAX_PATH];
    if (SUCCEEDED(SHGetFolderPathW(nullptr, csidl, nullptr, SHGFP_TYPE_CURRENT, buf)))
        return buf;
    return L"";
}

typedef LONG (WINAPI* RtlGetVersionFn)(RTL_OSVERSIONINFOW*);

static bool IsWindows10OrNewer()
{
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (!ntdll) return true;
    auto fn = (RtlGetVersionFn)(void*)GetProcAddress(ntdll, "RtlGetVersion");
    if (!fn) return true;
    RTL_OSVERSIONINFOW oi;
    ZeroMemory(&oi, sizeof(oi));
    oi.dwOSVersionInfoSize = sizeof(oi);
    if (fn(&oi) != 0) return true;
    return oi.dwMajorVersion >= 10;
}

static bool MkdirP(const std::wstring& path)
{
    if (path.empty()) return true;
    if (GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES) return true;

    size_t pos = 0;
    while ((pos = path.find(L'\\', pos)) != std::wstring::npos)
    {
        std::wstring part = path.substr(0, pos);
        if (!part.empty() && part.back() != L':')
            CreateDirectoryW(part.c_str(), nullptr);
        pos++;
    }
    CreateDirectoryW(path.c_str(), nullptr);
    return GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES;
}

static bool ExtractPayload(const std::wstring& destPath, std::wstring& err)
{
    HRSRC hrsrc = FindResourceW(g_hInst, MAKEINTRESOURCEW(IDR_PAYLOAD), RT_RCDATA);
    if (!hrsrc) { err = L"فایل برنامه داخل نصب‌کننده پیدا نشد."; return false; }
    HGLOBAL hg = LoadResource(g_hInst, hrsrc);
    if (!hg) { err = L"بارگذاری فایل برنامه ممکن نشد."; return false; }
    void* data = LockResource(hg);
    DWORD size = SizeofResource(g_hInst, hrsrc);
    if (!data || size == 0) { err = L"فایل برنامه خالی است."; return false; }

    HANDLE h = CreateFileW(destPath.c_str(), GENERIC_WRITE, 0, nullptr,
                           CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) { err = L"نوشتن فایل ممکن نشد: " + destPath; return false; }
    DWORD written = 0;
    BOOL ok = WriteFile(h, data, size, &written, nullptr);
    CloseHandle(h);

    if (!ok || written != size)
    {
        DeleteFileW(destPath.c_str());
        err = L"نوشتن فایل ناقص بود.";
        return false;
    }
    return true;
}

static void CreateShortcut(const std::wstring& target, const std::wstring& lnkPath)
{
    if (target.empty() || lnkPath.empty()) return;
    IShellLinkW* psl = nullptr;
    HRESULT hr = CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER,
                                  IID_IShellLinkW, (void**)&psl);
    if (FAILED(hr) || !psl) return;

    psl->SetPath(target.c_str());
    psl->SetDescription(L"کانکت وایفای");
    psl->SetIconLocation(target.c_str(), 0);

    std::wstring dir = target;
    size_t slash = dir.find_last_of(L'\\');
    if (slash != std::wstring::npos)
    {
        dir = dir.substr(0, slash);
        psl->SetWorkingDirectory(dir.c_str());
    }

    IPersistFile* ppf = nullptr;
    if (SUCCEEDED(psl->QueryInterface(IID_IPersistFile, (void**)&ppf)))
    {
        ppf->Save(lnkPath.c_str(), TRUE);
        ppf->Release();
    }
    psl->Release();
}

static void Finish(HWND h)
{
    if (g_done) return;
    g_done = true;
    KillTimer(h, 1);
    DestroyWindow(h);
}

// ---------------------------------------------------------------------------
// Step machine
// ---------------------------------------------------------------------------
static void RunStep(HWND h)
{
    switch (g_step)
    {
    case 0:
        SetLabel(L"در حال بررسی پیش‌نیازها…");
        g_step++;
        break;

    case 1:
        // پیش‌نیاز اصلی: ویندوز 10 یا جدیدتر
        if (!IsWindows10OrNewer())
        {
            SetLabel(L"سیستم این پیش‌نیاز را ندارد.");
            MessageBoxW(h,
                        L"برای اجرای کانکت وایفای به ویندوز 10 یا جدیدتر نیاز است.\n"
                        L"لطفاً ابتدا ویندوز را به‌روزرسانی کنید و سپس دوباره نصب کنید.",
                        L"پیش‌نیاز", MB_OK | MB_ICONWARNING | MB_RTLREADING);
            PostQuitMessage(0);
            return;
        }
        SetLabel(L"پیش‌نیازها کامل است.");
        g_step++;
        break;

    case 2:
        // پیش‌نیاز دوم: دسترسی مدیریت (برای قوانین فایروال لازم است)
        if (!IsUserAnAdmin())
        {
            wchar_t self[MAX_PATH];
            GetModuleFileNameW(g_hInst, self, MAX_PATH);
            ShellExecuteW(h, L"runas", self, nullptr, nullptr, SW_SHOWNORMAL);
            PostQuitMessage(0);
            return;
        }
        g_step++;
        break;

    case 3:
    {
        SetLabel(L"در حال نصب برنامه…");
        std::wstring local = GetFolder(CSIDL_LOCAL_APPDATA);
        if (local.empty()) local = GetFolder(CSIDL_PROFILE);
        g_installDir = local + L"\\Programs\\ConnectWifi";
        g_installedExe = g_installDir + L"\\ConnectWifi.exe";

        std::wstring err;
        if (!MkdirP(g_installDir) || !ExtractPayload(g_installedExe, err))
        {
            MessageBoxW(h, (L"نصب کامل نشد.\n" + err).c_str(),
                        L"خطا در نصب", MB_OK | MB_ICONERROR | MB_RTLREADING);
            PostQuitMessage(0);
            return;
        }
        SetLabel(L"برنامه نصب شد.");
        g_step++;
        break;
    }

    case 4:
    {
        SetLabel(L"در حال ساخت میان‌بر…");
        std::wstring desktop = GetFolder(CSIDL_DESKTOPDIRECTORY);
        std::wstring programs = GetFolder(CSIDL_PROGRAMS);
        if (!desktop.empty())
            CreateShortcut(g_installedExe, desktop + L"\\کانکت وایفای.lnk");
        if (!programs.empty())
            CreateShortcut(g_installedExe, programs + L"\\کانکت وایفای.lnk");
        g_step++;
        break;
    }

    case 5:
        SetLabel(L"در حال اجرای برنامه…");
        ShellExecuteW(nullptr, L"open", g_installedExe.c_str(), nullptr, g_installDir.c_str(), SW_SHOWNORMAL);
        g_step++;
        Finish(h);
        break;
    }
}

// ---------------------------------------------------------------------------
// Window proc
// ---------------------------------------------------------------------------
static LRESULT CALLBACK SetupWndProc(HWND h, UINT msg, WPARAM w, LPARAM l)
{
    switch (msg)
    {
    case WM_CREATE:
    {
        g_font = CreateFontW(-16, 0, 0, 0, FW_SEMIBOLD, 0, 0, 0, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY,
                             DEFAULT_PITCH, L"Segoe UI");
        g_label = CreateWindowExW(WS_EX_LAYOUTRTL, L"STATIC", L"در حال آماده‌سازی…",
                                  WS_CHILD | WS_VISIBLE | SS_CENTER,
                                  20, 60, 460, 80, h, nullptr, g_hInst, nullptr);
        SendMessageW(g_label, WM_SETFONT, (WPARAM)g_font, TRUE);
        SetTimer(h, 1, 550, nullptr);
        return 0;
    }
    case WM_TIMER:
        if (w == 1) RunStep(h);
        return 0;
    case WM_CTLCOLORSTATIC:
    {
        HDC dc = (HDC)w;
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, C_TEXT);
        return (LRESULT)GetStockObject(NULL_BRUSH);
    }
    case WM_ERASEBKGND:
    {
        RECT rc; GetClientRect(h, &rc);
        HBRUSH b = CreateSolidBrush(C_BG);
        FillRect((HDC)w, &rc, b);
        DeleteObject(b);

        HBRUSH panel = CreateSolidBrush(C_PANEL);
        HPEN pen = CreatePen(PS_SOLID, 1, C_BORDER);
        HGDIOBJ ob = SelectObject((HDC)w, panel), op = SelectObject((HDC)w, pen);
        RoundRect((HDC)w, 20, 20, rc.right - 20, rc.bottom - 20, 12, 12);
        SelectObject((HDC)w, ob); SelectObject((HDC)w, op);
        DeleteObject(panel); DeleteObject(pen);
        return 1;
    }
    case WM_DESTROY:
        if (g_font) DeleteObject(g_font);
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(h, msg, w, l);
}

// ---------------------------------------------------------------------------
// Entry
// ---------------------------------------------------------------------------
int WINAPI wWinMain(HINSTANCE hInst, HINSTANCE, PWSTR, int)
{
    g_hInst = hInst;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);

    WNDCLASSEXW wc;
    ZeroMemory(&wc, sizeof(wc));
    wc.cbSize = sizeof(wc);
    wc.hInstance = hInst;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.lpfnWndProc = SetupWndProc;
    wc.lpszClassName = SETUP_CLASS;
    wc.hIcon = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    wc.hIconSm = LoadIconW(hInst, MAKEINTRESOURCEW(1));
    RegisterClassExW(&wc);

    g_main = CreateWindowExW(0, SETUP_CLASS, L"نصب کانکت وایفای",
                             WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX,
                             CW_USEDEFAULT, CW_USEDEFAULT, 500, 220,
                             nullptr, nullptr, hInst, nullptr);
    if (!g_main) { CoUninitialize(); return 1; }

    // center on screen
    RECT rc; GetWindowRect(g_main, &rc);
    int w = rc.right - rc.left, h = rc.bottom - rc.top;
    int sx = GetSystemMetrics(SM_CXSCREEN), sy = GetSystemMetrics(SM_CYSCREEN);
    SetWindowPos(g_main, nullptr, (sx - w) / 2, (sy - h) / 2, 0, 0, SWP_NOSIZE | SWP_NOZORDER);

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
