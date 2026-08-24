# =====================================================================
#  NetGuard - build with the .NET SDK / Visual Studio MSBuild (optional).
#  The zero-install path is tools\build.cmd - this script is for people
#  who already have dotnet or Visual Studio installed.
# =====================================================================
param(
    [string]$Output = "$PSScriptRoot\..\release"
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "..\src\NetGuard\NetGuard.csproj"

New-Item -ItemType Directory -Force -Path $Output | Out-Null

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnet) {
    Write-Host "[build.ps1] Building with dotnet SDK..." -ForegroundColor Cyan
    dotnet build $project -c Release
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }
    $built = Join-Path $PSScriptRoot "..\src\NetGuard\bin\Release\net40\NetGuard.exe"
    if (Test-Path $built) {
        Copy-Item $built (Join-Path $Output "NetGuard.exe") -Force
        Write-Host "[OK] $Output\NetGuard.exe" -ForegroundColor Green
    }
    exit 0
}

$msbuild = Get-Command msbuild -ErrorAction SilentlyContinue
if ($msbuild) {
    Write-Host "[build.ps1] Building with MSBuild..." -ForegroundColor Cyan
    msbuild $project /p:Configuration=Release
    if ($LASTEXITCODE -ne 0) { throw "msbuild failed" }
    exit 0
}

Write-Warning "dotnet / msbuild not found. Use tools\build.cmd instead (zero-install, in-box compiler)."
exit 1
