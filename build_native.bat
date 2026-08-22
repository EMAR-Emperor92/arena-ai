@echo off
setlocal
cd /d "%~dp0"

where zig >nul 2>nul
if errorlevel 1 (
    echo [!] Zig not found. Download it from https://ziglang.org/download/ and add it to PATH.
    pause
    exit /b 1
)

if not exist release mkdir release

echo == Building main app ==
pushd Native
zig rc /fo app.res app.rc
popd
zig c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w ^
    Native\main.cpp Native\app.res ^
    -lole32 -loleaut32 -lshell32 -lcomctl32 -ladvapi32 -lcomdlg32 -lgdi32 -luser32 -lkernel32 ^
    -o release\ConnectWifi.exe
if errorlevel 1 goto :fail

echo == Building setup (bootstrapper) ==
copy /Y release\ConnectWifi.exe Native\payload.exe >nul
pushd Native
zig rc /fo setup.res setup.rc
popd
zig c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w ^
    Native\setup.cpp Native\setup.res ^
    -lole32 -loleaut32 -lshell32 -lgdi32 -luser32 -ladvapi32 -lkernel32 ^
    -o release\ConnectWifi-Setup.exe
del /Q Native\payload.exe >nul 2>nul
if errorlevel 1 goto :fail

echo == Building keygen (developer tool) ==
if not exist tools mkdir tools
zig c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,console -O2 -w ^
    Native\keygen.cpp ^
    -luser32 -lkernel32 ^
    -o tools\ConnectWifi-Keygen.exe
if errorlevel 1 goto :fail

echo.
echo [OK] Done:
echo   release\ConnectWifi.exe
echo   release\ConnectWifi-Setup.exe
echo   tools\ConnectWifi-Keygen.exe
pause
endlocal
exit /b 0

:fail
echo [!] Build failed.
pause
endlocal
exit /b 1
