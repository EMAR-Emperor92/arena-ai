#!/usr/bin/env bash
# Builds کانکت وایفای (native Win32) + its Setup bootstrapper into Windows .exe files.
# Requires Zig (>= 0.12) on PATH, or set ZIG=/path/to/zig
set -euo pipefail
cd "$(dirname "$0")"

ZIG="${ZIG:-zig}"
if ! command -v "$ZIG" >/dev/null 2>&1; then
    echo "Zig not found. Install it (https://ziglang.org) or set ZIG=/path/to/zig" >&2
    exit 1
fi

mkdir -p release

echo "==> Compiling resources (main app)"
(cd Native && "$ZIG" rc /fo app.res app.rc)

echo "==> Building main app"
"$ZIG" c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w \
    Native/main.cpp Native/app.res \
    -lole32 -loleaut32 -lshell32 -lcomctl32 -ladvapi32 -lcomdlg32 -lgdi32 -luser32 -lkernel32 \
    -o release/ConnectWifi.exe

echo "==> Building setup (bootstrapper)"
cp release/ConnectWifi.exe Native/payload.exe
(cd Native && "$ZIG" rc /fo setup.res setup.rc)
"$ZIG" c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w \
    Native/setup.cpp Native/setup.res \
    -lole32 -loleaut32 -lshell32 -lgdi32 -luser32 -ladvapi32 -lkernel32 \
    -o release/ConnectWifi-Setup.exe
rm -f Native/payload.exe

echo "==> Building keygen (developer tool)"
mkdir -p tools
"$ZIG" c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,console -O2 -w \
    Native/keygen.cpp \
    -luser32 -lkernel32 \
    -o tools/ConnectWifi-Keygen.exe

echo ""
echo "Done:"
echo "  release/ConnectWifi.exe"
echo "  release/ConnectWifi-Setup.exe"
echo "  tools/ConnectWifi-Keygen.exe"
