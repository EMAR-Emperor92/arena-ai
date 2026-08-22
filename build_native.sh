#!/usr/bin/env bash
# Builds کانکت وایفای (Connect Wifi) — native Win32 — into a Windows .exe using Zig.
# Requires Zig (>= 0.12) on PATH, or set ZIG=/path/to/zig
set -euo pipefail
cd "$(dirname "$0")"

ZIG="${ZIG:-zig}"
if ! command -v "$ZIG" >/dev/null 2>&1; then
    echo "Zig not found. Install it (https://ziglang.org) or set ZIG=/path/to/zig" >&2
    exit 1
fi

mkdir -p release

echo "Compiling resources..."
"$ZIG" rc /fo Native/app.res Native/app.rc

echo "Cross-compiling Windows EXE (x86_64) ..."
"$ZIG" c++ -target x86_64-windows-gnu -municode -Wl,--subsystem,windows -O2 -w \
    Native/main.cpp Native/app.res \
    -lole32 -loleaut32 -lshell32 -lcomctl32 -ladvapi32 -lcomdlg32 -lgdi32 -luser32 -lkernel32 \
    -o release/ConnectWifi.exe

echo ""
echo "Done: release/ConnectWifi.exe"
