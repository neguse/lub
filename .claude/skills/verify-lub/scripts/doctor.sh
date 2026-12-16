#!/usr/bin/env bash
# Read-only check that this checkout's lub is worth driving: built, newer than its sources (its C, and the tcs it compiles games with),
# with --virtual, and the device of the backend the run will use.
#   doctor.sh [<backend>]   (default: $LUB_VERIFY_BACKEND, else sdlgpu:lavapipe)
set -uo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd)"
backend="${1:-${LUB_VERIFY_BACKEND:-sdlgpu:lavapipe}}"
lub="$repo/build-release-linux/lub"
bad=0
ok() { echo "ok   $*"; }
ng() { echo "NG   $*"; bad=1; }

if [ -x "$lub" ]; then
  ok "lub: $lub"
  # The C side, tcs (src/tcs, converted to C into lub), cs-lib (embedded in lub; --mount cs-lib=cs-lib reads it from disk)
  # and lider (embedded in lub for lub edit; --mount lider=lider/src reads it from disk) make lub stale
  stale="$(find "$repo/src" "$repo/include" "$repo/CMakeLists.txt" "$repo/cmake" "$repo/cs-lib" "$repo/lider/src" -type f -newer "$lub" \
    \( -name '*.c' -o -name '*.h' -o -name '*.cpp' -o -name 'CMakeLists.txt' -o -name '*.cmake' -o -path "$repo/src/tcs/*.cs" -o -path "$repo/cs-lib/*.cs" \
    -o -path "$repo/lider/src/*.cs" \) -not -path '*/bin/*' -not -path '*/obj/*' -not -path '*/.lub/*' -print -quit 2>/dev/null)"
  if [ -n "$stale" ]; then ng "lub is older than $stale (run scripts/build-release.sh)"; else ok "lub is newer than its sources"; fi
  if "$lub" --help 2>&1 | grep -- '--virtual' >/dev/null; then ok "lub has --virtual"; else ng "lub --help has no --virtual"; fi
else
  ng "no $lub (run scripts/build-release.sh)"
fi

# Only features/lider.md needs it: lub edit reads lider's kana-kanji dictionary from lider/data next to lub's directory
if [ -f "$repo/lider/data/mozc.dict" ]; then ok "lider's dictionary: $repo/lider/data/mozc.dict"; else echo "warn no lider/data/mozc.dict (lub edit converts no kana; lider/scripts/build-dict.sh data makes it)"; fi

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
