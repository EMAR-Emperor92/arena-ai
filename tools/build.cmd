@echo off
rem =====================================================================
rem  NetGuard - ZERO-DEPENDENCY BUILD
rem  Uses the C# compiler that ships INSIDE Windows (.NET Framework 4.x).
rem  Works on: Windows 7 SP1 / 8 / 8.1 / 10 / 11 - no Visual Studio,
rem  no SDK, no internet required. Output: release\NetGuard.exe
rem =====================================================================
setlocal enabledelayedexpansion
set "ROOT=%~dp0.."
set "SRC=%ROOT%\src\NetGuard"
set "OUT=%ROOT%\release"
set "MANIFEST=%SRC%\app.manifest"
set "ICON=%ROOT%\assets\app.ico"

rem ---- locate the in-box .NET 4.x compiler (prefer 64-bit) ----
set "BASE=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%BASE%\csc.exe" set "BASE=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%BASE%\csc.exe" (
    echo [ERROR] .NET Framework 4.x compiler not found.
    echo         Install .NET Framework 4.8 from microsoft.com and retry.
    exit /b 1
)

rem ---- WPF assemblies live in the WPF subfolder of the framework dir ----
set "WPF=%BASE%\WPF"
if not exist "%WPF%\PresentationFramework.dll" (
    echo [ERROR] WPF assemblies not found under "%WPF%".
    exit /b 1
)

if not exist "%OUT%" mkdir "%OUT%"

rem ---- collect sources (quoted, spaces-safe) ----
set "RSP=%TEMP%\netguard_sources.rsp"
if exist "%RSP%" del "%RSP%" >nul 2>&1
for /f "usebackq delims=" %%F in (`dir /s /b "%SRC%\*.cs"`) do echo "%%F">>"%RSP%"

set "ARGS=/nologo /target:winexe /platform:anycpu /optimize+ /warn:1"
set "ARGS=%ARGS% /out:"%OUT%\NetGuard.exe""
set "ARGS=%ARGS% /win32manifest:"%MANIFEST%""
if exist "%ICON%" set "ARGS=%ARGS% /win32icon:"%ICON%""
set "ARGS=%ARGS% /r:"%WPF%\PresentationFramework.dll""
set "ARGS=%ARGS% /r:"%WPF%\PresentationCore.dll""
set "ARGS=%ARGS% /r:"%WPF%\WindowsBase.dll""
set "ARGS=%ARGS% /r:"%WPF%\System.Xaml.dll""
set "ARGS=%ARGS% /r:"%BASE%\System.dll""
set "ARGS=%ARGS% /r:"%BASE%\System.Core.dll""
set "ARGS=%ARGS% /r:"%BASE%\System.Drawing.dll""
set "ARGS=%ARGS% /r:"%BASE%\System.Xml.dll""
set "ARGS=%ARGS% /r:"%BASE%\Microsoft.CSharp.dll""
set "ARGS=%ARGS% @"%RSP%""

echo Building NetGuard with in-box compiler...
echo   %BASE%\csc.exe
"%BASE%\csc.exe" %ARGS%
if errorlevel 1 (
    echo.
    echo [FAILED] Build returned errors - see messages above.
    del "%RSP%" >nul 2>&1
    exit /b 1
)

del "%RSP%" >nul 2>&1
echo.
echo [OK] Built: %OUT%\NetGuard.exe
echo      Right-click NetGuard.exe ^> "Run as administrator" is NOT needed -
echo      the app asks for permission itself when you press the switches.
endlocal
