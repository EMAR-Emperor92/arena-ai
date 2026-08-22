// کانکت وایفای — license key generator (developer tool, console).
// Usage: keygen.exe <days> <std|pro> [name]
//   days  = 0 for unlimited, or number of days of validity
//   name  = optional customer name (ASCII recommended for console input)
// Writes the key to stdout and to key.txt (UTF-8).

#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <string>
#include <cstdio>
#include "license_common.h"

int wmain(int argc, wchar_t* argv[])
{
    int days = 0;
    int edition = 1;
    std::wstring name;

    if (argc > 1) days = _wtoi(argv[1]);
    if (argc > 2)
    {
        std::wstring e = argv[2];
        for (auto& c : e) c = (wchar_t)towlower(c);
        edition = (e == L"std") ? 0 : 1;
    }
    if (argc > 3) name = argv[3];

    std::wstring key = lic::EncodeLicense(edition, days, name);

    DWORD w = 0;
    std::wstring line = key + L"\r\n";
    HANDLE out = GetStdHandle(STD_OUTPUT_HANDLE);
    WriteConsoleW(out, line.c_str(), (DWORD)line.size(), &w, nullptr);

    HANDLE f = CreateFileW(L"key.txt", GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f != INVALID_HANDLE_VALUE)
    {
        std::string u8 = lic::WideToUtf8(key + L"\n");
        WriteFile(f, u8.data(), (DWORD)u8.size(), &w, nullptr);
        CloseHandle(f);
    }
    return 0;
}
