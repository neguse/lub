#!/usr/bin/env bash
# Linux only: run lub with a window on a private Xvfb display and send real X input with xdotool,
# so the input goes the way a player's does (X server -> SDL -> OnEvent / Input.*), which --control skips.
#   os-input.sh <run> <xdotool script> [<backend>]
# Each line of the script is either the arguments of one xdotool command (WINDOW is replaced by lub's window)
# or "sleep <seconds>", or "screenshot <name>" (the screen to <run>/proof/<name>.png); blank lines and "#" lines are skipped.
# Writes <run>/proof/os-input.stdout (what the game printed) and os-input.stderr.
set -euo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd)"
run="$(cd "${1:?usage: os-input.sh <run> <xdotool script> [<backend>]}" && pwd)"
script="$(cd "$(dirname "${2:?}")" && pwd)/$(basename "$2")"
backend="${3:-${LUB_VERIFY_BACKEND:-sdlgpu:lavapipe}}"
proof="$run/proof"
entry="$(cd "$run/game" && ls *.csproj | head -1)"

unset WAYLAND_DISPLAY WAYLAND_SOCKET
export XDG_RUNTIME_DIR="$run/xdg"
export LUB_TCS="${LUB_TCS:-dotnet $repo/build-tcs/tcs.dll}" LUB_CS_LIB="${LUB_CS_LIB:-$repo/cs-lib}"

# -displayfd lets Xvfb pick a free display, so this never takes the user's display or another run's
Xvfb -displayfd 5 -screen 0 1280x720x24 -nolisten tcp 5>"$run/xdg/display" >"$proof/os-input.xvfb" 2>&1 &
xvfb=$!
for _ in $(seq 1 50); do [ -s "$run/xdg/display" ] && break; sleep 0.2; done
[ -s "$run/xdg/display" ] || { echo "os-input: Xvfb did not start" >&2; kill "$xvfb"; exit 1; }
export DISPLAY=":$(cat "$run/xdg/display")"
lub=""
finish() {
  [ -n "$lub" ] && kill "$lub" 2>/dev/null
  kill "$xvfb" 2>/dev/null
  wait 2>/dev/null || true
}
trap finish EXIT

(cd "$run/game" && exec "$repo/build-release-linux/lub" "$entry" --backend "$backend" \
  >"$proof/os-input.stdout" 2>"$proof/os-input.stderr") &
lub=$!
win=""
for _ in $(seq 1 300); do
  win="$(xdotool search --onlyvisible --name . 2>/dev/null | head -1 || true)"
  [ -n "$win" ] && break
  kill -0 "$lub" 2>/dev/null || { echo "os-input: lub ended before its window came" >&2; exit 1; }
  sleep 1
done
[ -n "$win" ] || { echo "os-input: no window in 300 s" >&2; exit 1; }
# The window shows before the game's first frame; wait for the build and OnInit
until grep -q 'ready' "$proof/os-input.stderr" 2>/dev/null; do sleep 0.5; done
sleep 2
xdotool windowactivate --sync "$win" >/dev/null 2>&1 || true
xdotool windowfocus --sync "$win"

while IFS= read -r line || [ -n "$line" ]; do
  case "$line" in
    ''|'#'*) continue ;;
    sleep\ *) sleep "${line#sleep }"; continue ;;
    screenshot\ *) import -window root "$proof/${line#screenshot }.png"; continue ;;
  esac
  # shellcheck disable=SC2086
  xdotool ${line//WINDOW/$win}
  sleep 0.2
done <"$script"

sleep 1
if kill -0 "$lub" 2>/dev/null; then echo "os-input: lub still running after the script; stopping it"; kill "$lub"; fi
wait "$lub" && code=0 || code=$?
lub=""
echo "$proof/os-input.stdout: lub exit $code"
