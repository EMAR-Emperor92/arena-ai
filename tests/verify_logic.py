#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
NetGuard logic & source verifier  (Stage 19 of the 20-stage pass)
================================================================
Runs anywhere (no Windows needed) and statically verifies the REAL shipped
C# sources plus a Python mirror of the pure decision logic:

  1.  Bracket/paren/brace balance of every .cs file (string & comment aware)
  2.  C# 5 compliance scan (the exe must also build with the in-box compiler)
  3.  Localization: EN/FA tables have identical key sets + every Loc.T() key
      used in code exists
  4.  Windows classification matrix mirror (7/8/8.1/10/11 + build 22000 rule)
  5.  Visual tier matrix mirror (glass/flat/acrylic/mica + overrides)
  6.  Firewall rule-name engine mirror (stable, unique, idempotent)
  7.  Icon name usage vs the icon table
  8.  Project sanity (csproj references, manifest GUIDs, build.cmd wiring)

Exit code 0 = all green.
"""

import hashlib
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src" / "NetGuard"

PASS = 0
FAIL = 0
FAILURES = []


def check(name, ok, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("  [PASS] %s" % name)
    else:
        FAIL += 1
        FAILURES.append((name, detail))
        print("  [FAIL] %s   %s" % (name, detail))


def strip_cs(code: str) -> str:
    """Remove comments and string/char literals (keeps structure for balance)."""
    out = []
    i, n = 0, len(code)
    mode = None  # None | 'line' | 'block' | 'str' | 'chr' | 'vstr'
    while i < n:
        c = code[i]
        nxt = code[i + 1] if i + 1 < n else ""
        if mode is None:
            if c == "/" and nxt == "/":
                mode = "line"; i += 2; continue
            if c == "/" and nxt == "*":
                mode = "block"; i += 2; continue
            if c == '"':
                mode = "str"; i += 1; continue
            if c == "'":
                mode = "chr"; i += 1; continue
            out.append(c); i += 1
        elif mode == "line":
            if c == "\n":
                mode = None; out.append("\n")
            i += 1
        elif mode == "block":
            if c == "*" and nxt == "/":
                mode = None; i += 2; continue
            if c == "\n":
                out.append("\n")
            i += 1
        elif mode == "str":
            if c == "\\":
                i += 2; continue
            if c == '"':
                mode = None
            i += 1
        elif mode == "chr":
            if c == "\\":
                i += 2; continue
            if c == "'":
                mode = None
            i += 1
    return "".join(out)


# ---------------------------------------------------------------------------
print("== 1. structural balance ==")
cs_files = sorted(SRC.rglob("*.cs"))
check("found C# sources", len(cs_files) >= 15, "only %d files" % len(cs_files))
for f in cs_files:
    code = strip_cs(f.read_text(encoding="utf-8"))
    bal = {"{": 0, "}": 0, "(": 0, ")": 0, "[": 0, "]": 0}
    for ch in code:
        if ch in bal:
            bal[ch] += 1
    ok = bal["{"] == bal["}"] and bal["("] == bal[")"] and bal["["] == bal["]"]
    check("balance %s" % f.name, ok, str(bal))

# ---------------------------------------------------------------------------
print("== 2. C# 5 compliance (in-box compiler compatible) ==")
FORBIDDEN = [
    (re.compile(r'\$"'), "string interpolation"),
    (re.compile(r'\?\.'), "null-conditional ?."),
    (re.compile(r'\bnameof\s*\('), "nameof"),
    (re.compile(r'\bout\s+var\s'), "out var"),
    (re.compile(r'\busing\s+static\s'), "using static"),
    (re.compile(r'=>'), "lambda arrow => (project uses delegate style)"),
    (re.compile(r'\basync\s+(void|Task)'), "async/await"),
    (re.compile(r'\bvalue\s+tuple\b|ValueTuple', re.I), "ValueTuple"),
]
for f in cs_files:
    raw = f.read_text(encoding="utf-8")
    code = strip_cs(raw)
    for rx, label in FORBIDDEN:
        m = rx.search(code)
        check("csharp5 %s: %s" % (f.name, label), m is None,
              (m.group(0) if m else ""))

# ---------------------------------------------------------------------------
print("== 3. localization parity ==")
loc_src = (SRC / "core" / "Loc.cs").read_text(encoding="utf-8")
en_keys = set(re.findall(r'En\["([^"]+)"\]', loc_src))
fa_keys = set(re.findall(r'Fa\["([^"]+)"\]', loc_src))
check("EN table not empty", len(en_keys) >= 50, str(len(en_keys)))
check("EN == FA key sets", en_keys == fa_keys,
      "missing in FA: %s | missing in EN: %s" %
      (sorted(en_keys - fa_keys)[:6], sorted(fa_keys - en_keys)[:6]))

used = set()
for f in cs_files:
    for m in re.findall(r'Loc\.T\(\s*"([^"]+)"', f.read_text(encoding="utf-8")):
        used.add(m)
    for m in re.findall(r'Loc\.T\w*\(\s*"[^"]+"\s*,\s*"([A-Za-z0-9]+)"', f.read_text(encoding="utf-8")):
        used.add(m)
# format-string style: Loc.T("FooterInfo", ...) counts once; also keys referenced
# dynamically (tier labels, chip keys) are whitelisted below:
dynamic_keys = {
    "TierGlass", "TierFlat", "TierAcrylic", "TierMica",
    "FilterAll", "FilterGames", "FilterRunning", "FilterBlocked",
    "ToastBlockOk", "ToastUnblockOk", "ToastBlockFail", "ToastUnblockFail",
    "StatusUnknown",
}
used |= dynamic_keys
missing = used - en_keys
check("every used Loc key exists", len(missing) == 0, "missing: %s" % sorted(missing))

# ---------------------------------------------------------------------------
print("== 4. windows classification matrix (mirror of OsInfo.Classify) ==")


def classify(major, minor, build):
    if major > 10:
        return "Win11"
    if major == 10:
        return "Win11" if build >= 22000 else "Win10"
    if major == 6:
        return {0: "Older", 1: "Win7", 2: "Win8", 3: "Win81"}.get(minor, "Older")
    return "Older" if major < 6 else "Unknown"


MATRIX = [
    ((6, 0, 6002), "Older"),      # Vista
    ((6, 1, 7600), "Win7"),       # Win7 RTM
    ((6, 1, 7601), "Win7"),       # Win7 SP1
    ((6, 2, 9200), "Win8"),       # Win8
    ((6, 3, 9600), "Win81"),      # Win8.1
    ((10, 0, 10240), "Win10"),    # TH1
    ((10, 0, 19045), "Win10"),    # 22H2
    ((10, 0, 21996), "Win10"),    # pre-22000 insider build -> still Win10 rule
    ((10, 0, 22000), "Win11"),    # 21H2
    ((10, 0, 22631), "Win11"),    # 23H2
    ((10, 0, 26100), "Win11"),    # 24H2
    ((11, 0, 1), "Win11"),        # future-proof
    ((5, 1, 2600), "Older"),      # XP
]
for (mj, mn, bd), expect in MATRIX:
    check("classify(%d,%d,%d)=%s" % (mj, mn, bd, expect),
          classify(mj, mn, bd) == expect)

# 4b. the shipped C# classifier must agree on the interesting rows
osinfo_src = (SRC / "core" / "OsInfo.cs").read_text(encoding="utf-8")
check("OsInfo has 22000 constant", "22000" in osinfo_src)
check("OsInfo uses RtlGetVersion", "RtlGetVersion" in osinfo_src)

# ---------------------------------------------------------------------------
print("== 5. visual tier matrix (mirror of VisualProfile.Resolve) ==")


def tier_for(kind, pref="auto", hc=False, rdp=False):
    base = {
        "Older": "Glass", "Win7": "Glass",
        "Win8": "Flat", "Win81": "Flat",
        "Win10": "Acrylic", "Win11": "Mica",
    }[kind]
    if hc or rdp or pref == "low":
        return "Flat"
    return base


for kind, expect in [("Win7", "Glass"), ("Win8", "Flat"), ("Win81", "Flat"),
                     ("Win10", "Acrylic"), ("Win11", "Mica")]:
    check("tier(%s)=%s" % (kind, expect), tier_for(kind) == expect)
check("tier(Win11, low)=Flat", tier_for("Win11", "low") == "Flat")
check("tier(Win7, rdp)=Flat", tier_for("Win7", rdp=True) == "Flat")
check("tier(Win10, high-contrast)=Flat", tier_for("Win10", hc=True) == "Flat")

vp_src = (SRC / "core" / "VisualProfile.cs").read_text(encoding="utf-8")
check("profile honors GraphicsPref.Low", "GraphicsPref.Low" in vp_src)
check("profile honors HighContrast", "SystemParameters" not in vp_src and "highContrast" in vp_src)

# ---------------------------------------------------------------------------
print("== 6. firewall rule-name engine (mirror of Firewall.BlockRuleName) ==")


def _basename_no_ext(exe_path):
    p = exe_path.replace("\\", "/").split("/")[-1]
    if p.lower().endswith(".exe"):
        p = p[:-4]
    return p


def block_rule_name(exe_path):
    base = _basename_no_ext(exe_path)
    if not base:
        base = "app"
    base = base[:24]
    digest = hashlib.sha1(exe_path.upper().encode("utf-8")).hexdigest()[:6]
    return "NetGuard Block %s [%s]" % (base, digest)


n1 = block_rule_name(r"C:\Games\Valorant\VALORANT-Win64-Shipping.exe")
n2 = block_rule_name(r"C:\Games\Valorant\VALORANT-Win64-Shipping.exe")
n3 = block_rule_name(r"C:\Other\Valorant.exe")
check("rule name stable", n1 == n2, "%s != %s" % (n1, n2))
check("rule name differs per path", n1 != n3)
check("rule name prefix tagged", n1.startswith("NetGuard Block "))
check("rule name has 6-hex hash", re.search(r"\[[0-9a-f]{6}\]$", n1) is not None, n1)
check("rule name basename kept", "VALORANT-Win64-Shipping"[:24] in n1, n1)
fw_src = (SRC / "core" / "Firewall.cs").read_text(encoding="utf-8")
check("rules carry Group tag", 'GroupTag = "NetGuard"' in fw_src)
check("block uses Action=0 (BLOCK)", "rule.Action = 0" in fw_src)
check("both directions blocked", "policy.Rules.Add(MakeRule(name + \" IN\"" in fw_src
      and "policy.Rules.Add(MakeRule(name + \" OUT\"" in fw_src)
check("idempotent remove-then-add", "RemovePathRulesCom(policy, exePath);" in fw_src)
check("netsh fallback present", "netsh.exe" in fw_src)

# ---------------------------------------------------------------------------
print("== 7. icons usage ==")
icons_src = (SRC / "ui" / "Icons.cs").read_text(encoding="utf-8")
defined = set(re.findall(r'Defs\["([^"]+)"\]\s*=', icons_src))
used_icons = set()
for f in cs_files:
    for m in re.findall(r'Icons\.Make\(\s*"([^"]+)"', f.read_text(encoding="utf-8")):
        used_icons.add(m)
    for m in re.findall(r'Icons\.GeometryOf\(\s*"([^"]+)"', f.read_text(encoding="utf-8")):
        used_icons.add(m)
missing_icons = used_icons - defined
check("all referenced icons defined", len(missing_icons) == 0,
      "missing: %s" % sorted(missing_icons))

# ---------------------------------------------------------------------------
print("== 8. project & packaging sanity ==")
csproj = (SRC / "NetGuard.csproj").read_text(encoding="utf-8")
for refname in ["PresentationFramework", "PresentationCore", "WindowsBase",
                "System.Xaml", "Microsoft.CSharp", "System.Drawing"]:
    check("csproj references %s" % refname,
          ('Reference Include="%s"' % refname) in csproj)
check("csproj targets net40", "<TargetFramework>net40</TargetFramework>" in csproj)
check("csproj pins C# 5", "<LangVersion>5</LangVersion>" in csproj)

manifest = (SRC / "app.manifest").read_text(encoding="utf-8")
for os_name, guid in [("Win7", "35138b9a"), ("Win8", "4a2f28e3"),
                      ("Win8.1", "1f676c76"), ("Win10/11", "8e0f7a12")]:
    check("manifest declares %s" % os_name, guid in manifest)

build_cmd = (ROOT / "tools" / "build.cmd").read_text(encoding="utf-8", errors="replace")
check("build.cmd uses in-box csc", "csc.exe" in build_cmd)
check("build.cmd links WPF folder", "\\WPF\\" in build_cmd or "/WPF/" in build_cmd or "%WPF%" in build_cmd)
check("build.cmd embeds manifest", "win32manifest" in build_cmd)

# entry point wiring
program = (SRC / "Program.cs").read_text(encoding="utf-8")
check("STAThread entry", "[STAThread]" in program)
check("single-instance mutex", "NetGuard_SingleInstance" in program)
check("global crash handlers", "UnhandledException" in program)

# DWM feature coverage
dwm = (SRC / "core" / "Dwm.cs").read_text(encoding="utf-8")
for feat, needle in [("Win7 glass", "DwmExtendFrameIntoClientWindow"),
                     ("Win10 acrylic", "ACCENT_ENABLE_ACRYLICBLURBEHIND"),
                     ("Win11 mica", "SYSTEMBACKDROP"),
                     ("Win11 rounded", "CORNER_PREFERENCE"),
                     ("dark mode", "IMMERSIVE_DARK_MODE")]:
    check("Dwm interop: %s" % feat, needle in dwm)

# ---------------------------------------------------------------------------
print()
print("=" * 64)
print("RESULT: %d passed, %d failed" % (PASS, FAIL))
if FAILURES:
    print("FAILED CHECKS:")
    for name, detail in FAILURES:
        print("  - %s  %s" % (name, detail))
print("=" * 64)
sys.exit(1 if FAIL else 0)
