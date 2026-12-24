#!/usr/bin/env bash
# Runs a game in a window on a private Xvfb and sends it real X input with xdotool (Linux).
#   cd <game directory> && os-input.sh <proof dir> <file.xdo> <lub> <Entry>.csproj [more lub arguments]
# Each line of <file.xdo> is one xdotool command; WINDOW stands for the game's window, and
# "screenshot <name>" writes <proof dir>/<name>.png. The game's stdout and stderr go to <proof dir>/os-input.*.
# Exits with lub's exit code, or 1 when a step fails or the game is still running after the last line.
set -euo pipefail
proof="$(cd "$1" && pwd)"; xdo="$2"; shift 2
state="$(mktemp -d)"
# Only this Xvfb: X11 and no other video driver, no Wayland socket to fall back to (libwayland looks in
# XDG_RUNTIME_DIR), no sound device and no session bus, so the window, the sound and the screensaver inhibit
# never reach the desktop of the machine
unset WAYLAND_DISPLAY WAYLAND_SOCKET
export SDL_VIDEO_DRIVER=x11 SDL_AUDIO_DRIVER=dummy XDG_RUNTIME_DIR="$state"
export DBUS_SESSION_BUS_ADDRESS=unix:path=/dev/null DBUS_SYSTEM_BUS_ADDRESS=unix:path=/dev/null
# -displayfd: Xvfb picks a free display number itself, so runs at once never share one
Xvfb -displayfd 3 -screen 0 1280x720x24 -nolisten tcp -noreset 3>"$state/display" >"$proof/os-input.xvfb" 2>&1 &
xvfb=$!
game=
trap 'kill $game $xvfb 2>/dev/null; wait 2>/dev/null; rm -rf "$state"' EXIT
for _ in $(seq 50); do [ -s "$state/display" ] && break; sleep 0.2; done
export DISPLAY=":$(cat "$state/display")"
"$@" --state-dir "$state/lub" >"$proof/os-input.stdout" 2>"$proof/os-input.stderr" &
game=$!
window="$(timeout 120 xdotool search --sync --onlyvisible --pid "$game" | head -1)"
[ -n "$window" ] || { echo "os-input: no window (see $proof/os-input.stderr)" >&2; exit 1; }
# The window can show before the game has run Init: wait for the line that says what draws it. A broken source never gives one
timeout 60 sh -c 'until grep -qs "backend selected" "$0"/os-input.std*; do sleep 0.2; done' "$proof" ||
  { echo "os-input: the game did not start (see $proof/os-input.stderr)" >&2; exit 1; }
while read -ra step; do
  case "${step[0]:-#}" in
    \#*) continue ;;
    screenshot) import -window "$window" "$proof/${step[1]}.png" ;;
    *) timeout 60 xdotool "${step[@]/#WINDOW/$window}" </dev/null ;;
  esac
done <"$xdo"
for _ in $(seq 50); do kill -0 "$game" 2>/dev/null || break; sleep 0.2; done
if kill -0 "$game" 2>/dev/null; then echo "os-input: lub still running after the script" >&2; exit 1; fi
wait "$game"
