@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"

echo ============================================
echo   Connect Wifi (کانکت وایفای) - Build (Windows EXE)
echo ============================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [!] dotnet SDK not found.
    echo     Install .NET 8 SDK from: https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)

echo Building self-contained single-file EXE (win-x64)...
dotnet publish GameManager\GameManager.csproj -c Release -r win-x64 ^
    --self-contained true ^
    -p:PublishSingleFile=true ^
    -p:EnableCompressionInSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=false ^
    -p:DebugType=None ^
    -o release

if errorlevel 1 (
    echo [!] Build failed.
    pause
    exit /b 1
)

echo.
echo [OK] Done! Output: release\ConnectWifi.exe
pause
endlocal
