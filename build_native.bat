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

echo Compiling resources...
zig rc /fo Native\app.res Native\app.rc

echo Cross-compiling Windows EXE (x86_64)...
zig c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w ^
    Native\main.cpp Native\app.res ^
    -lole32 -loleaut32 -lshell32 -lcomctl32 -ladvapi32 -lcomdlg32 -lgdi32 -luser32 -lkernel32 ^
    -o release\ArenaGameManager.exe

if errorlevel 1 (
    echo [!] Build failed.
    pause
    exit /b 1
)

echo.
echo [OK] Done: release\ArenaGameManager.exe
pause
endlocal
