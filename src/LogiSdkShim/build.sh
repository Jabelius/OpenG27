#!/usr/bin/env bash
# Builds LogitechSteeringWheel.dll (the SDK shim) for x64 Windows.
#
# NOTE: this machine's Visual Studio 2022 Community install does not have the
# "Desktop development with C++" workload (no cl.exe / vcvars64.bat — only
# VC/Redist exists under VC/Auxiliary, no VC/Tools/MSVC). Since the x64
# Windows calling convention is a single unified ABI (no cdecl/stdcall
# distinction as on x86), a DLL built with MinGW-w64 GCC is ABI-compatible
# with any x64 game regardless of which compiler built it. We therefore use
# MinGW-w64 g++ (installed via `scoop install main/gcc`) instead of cl.exe.
# The exported names/signatures are guaranteed by LogitechSteeringWheel.def
# regardless of compiler.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

GCC_BIN="/c/Users/jarmo/scoop/apps/gcc/current/bin"
export PATH="$GCC_BIN:$PATH"

g++ -shared -std=c++17 -O2 -Wall \
  -o LogitechSteeringWheel.dll \
  shim.cpp HidG27.cpp Logging.cpp LogitechSteeringWheel.def \
  -static-libgcc -static-libstdc++ \
  -Wl,--out-implib,LogitechSteeringWheel.lib \
  -lhid -lsetupapi

echo "Built: $(pwd)/LogitechSteeringWheel.dll"
