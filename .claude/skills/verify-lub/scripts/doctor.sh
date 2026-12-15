#!/usr/bin/env bash
# Read-only check that this checkout's lub is worth driving: built, newer than its sources, with --control,
# a tcs to compile games, and the device of the backend the run will use.
#   doctor.sh [<backend>]   (default: $LUB_VERIFY_BACKEND, else sdlgpu:lavapipe)
set -uo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd)"
backend="${1:-${LUB_VERIFY_BACKEND:-sdlgpu:lavapipe}}"
lub="$repo/build-release-linux/lub"
tcs="$repo/build-tcs/tcs.dll"
bad=0
ok() { echo "ok   $*"; }
ng() { echo "NG   $*"; bad=1; }

if [ -x "$lub" ]; then
  ok "lub: $lub"
  # Games compile cs-lib from source at run time, so only the C side makes lub stale
  stale="$(find "$repo/src" "$repo/include" "$repo/CMakeLists.txt" "$repo/cmake" -type f -newer "$lub" \
    \( -name '*.c' -o -name '*.h' -o -name '*.cpp' -o -name 'CMakeLists.txt' -o -name '*.cmake' \) -print -quit 2>/dev/null)"
  if [ -n "$stale" ]; then ng "lub is older than $stale (run scripts/build-release.sh)"; else ok "lub is newer than the C sources"; fi
  if "$lub" --help 2>&1 | grep -- '--control' >/dev/null; then ok "lub has --control"; else ng "lub --help has no --control"; fi
else
  ng "no $lub (run scripts/build-release.sh)"
fi

# Only features/lider.md runs it; it links lub statically, so a lider player older than lub misses lub's changes
lider="$repo/lider/build/player/lider_player"
if [ -x "$lider" ] && [ -x "$lub" ]; then
  if [ "$lider" -ot "$lub" ]; then echo "warn lider player is older than lub (for features/lider.md, run lider/scripts/build-player.sh)"; else ok "lider player: $lider"; fi
fi

if command -v dotnet >/dev/null; then ok "dotnet: $(DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet --version)"; else ng "no dotnet on PATH"; fi
if [ -f "$tcs" ]; then
  stale="$(find "$repo/src/tcs" "$repo/src/tcs-system" -type f -name '*.cs' -newer "$tcs" -not -path '*/bin/*' -not -path '*/obj/*' -print -quit 2>/dev/null)"
  if [ -n "$stale" ]; then ng "tcs is older than $stale (run scripts/build-tcs-dotnet.sh)"; else ok "tcs: $tcs"; fi
else
  ng "no $tcs (run scripts/build-tcs-dotnet.sh)"
fi

case "$backend" in
  *:lavapipe)
    icd="$(ls /usr/share/vulkan/icd.d/lvp_icd*.json 2>/dev/null | head -1)"
    if [ -n "$icd" ]; then ok "backend $backend: $icd"; else ng "backend $backend: no lavapipe ICD in /usr/share/vulkan/icd.d (Arch: vulkan-swrast, Debian/Ubuntu: mesa-vulkan-drivers)"; fi ;;
  *:*.json)
    if [ -f "${backend#*:}" ]; then ok "backend $backend"; else ng "backend $backend: no such ICD manifest"; fi ;;
  *) ok "backend $backend (not a software device: it draws on this machine's GPU)" ;;
esac

[ "$bad" = 0 ] && echo "doctor: ok" || echo "doctor: NG"
exit "$bad"
