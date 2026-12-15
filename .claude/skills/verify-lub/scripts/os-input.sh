#!/usr/bin/env bash
# Linux only: run lub with a window on a private Xvfb display and send real X input with xdotool,
# so the input goes the way a player's does (X server -> SDL -> OnEvent / Input.*), which --control skips.
#   os-input.sh <run> <xdotool script> [<backend>]
# Each line of the script is either the arguments of one xdotool command (WINDOW is replaced by lub's window; split on
# blanks, no quotes or globs; not exec or behave, which start processes of their own)
# or "sleep <seconds>", or "screenshot <name>" (the screen to <run>/proof/<name>.png); blank lines and "#" lines are skipped.
# Writes <run>/proof/os-input.stdout (what the game printed), os-input.stderr and os-input.command (how lub was started).
set -euo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd)"
run="$(cd "${1:?usage: os-input.sh <run> <xdotool script> [<backend>]}" && pwd)"
script="$(cd "$(dirname "${2:?}")" && pwd)/$(basename "$2")"
backend="${3:-${LUB_VERIFY_BACKEND:-sdlgpu:lavapipe}}"
proof="$run/proof"
projects=("$run"/game/*.csproj)
[ "${#projects[@]}" = 1 ] && [ -f "${projects[0]}" ] || { echo "os-input: $run/game must have exactly one .csproj" >&2; exit 1; }
entry="$(basename "${projects[0]}")"
ready_timeout="${OS_INPUT_READY_TIMEOUT:-300}"
step_timeout="${OS_INPUT_STEP_TIMEOUT:-60}"
for t in "$ready_timeout" "$step_timeout"; do
  [[ "$t" =~ ^[1-9][0-9]*$ ]] || { echo "os-input: OS_INPUT_READY_TIMEOUT and OS_INPUT_STEP_TIMEOUT are whole seconds, not '$t'" >&2; exit 1; }
done

unset WAYLAND_DISPLAY WAYLAND_SOCKET
export XDG_RUNTIME_DIR="$run/xdg"
# Always this checkout's tcs and cs-lib, as drive.py does
export LUB_TCS="dotnet $repo/build-tcs/tcs.dll" LUB_CS_LIB="$repo/cs-lib"

# What this script starts dies with it however it dies (a second signal during the trap, SIGKILL), by the kernel:
# the trap below is only the polite path. lub's tcs guard ends tcs when lub goes. After setting that, the started
# process checks its parent is still this script: if the script died before (between fork and prctl), it ends at once.
# Start it as "( exec "${OWN[@]}" cmd ... ) &", so this script is its parent
OWN=(setpriv --pdeathsig KILL sh -c '[ "$PPID" = "$0" ] || exit 1; exec "$@"' "$$")
# A stop signal ends the script within a step's poll (bash would wait out a foreground child first)
trap 'exit 130' INT
trap 'exit 131' QUIT

# -displayfd lets Xvfb pick a free display, so this never takes the user's display or another run's.
# Its cwd is the run, so a leftover is found by cwd like the rest. It listens only on the abstract socket, so even a
# killed Xvfb leaves no /tmp/.X11-unix file
(cd "$run/xdg" && exec "${OWN[@]}" Xvfb -displayfd 5 -screen 0 1280x720x24 -nolisten tcp -nolisten unix \
  5>"$run/xdg/display" >"$proof/os-input.xvfb" 2>&1) &
xvfb=$!
for _ in $(seq 1 50); do [ -s "$run/xdg/display" ] && break; sleep 0.2; done
[ -s "$run/xdg/display" ] || { echo "os-input: Xvfb did not start" >&2; kill "$xvfb"; exit 1; }
export DISPLAY=":$(cat "$run/xdg/display")"
lub=""
# A game stuck in its code never reads the quit event SDL makes of SIGTERM, so SIGKILL after a grace period
stop_lub() {
  kill "$lub" 2>/dev/null || return 0
  for _ in $(seq 1 25); do kill -0 "$lub" 2>/dev/null || return 0; sleep 0.2; done
  kill -9 "$lub" 2>/dev/null || true
}
finish() {
  [ -n "$lub" ] && stop_lub
  kill "$xvfb" 2>/dev/null
  # Only these two: a running step dies with this script (OWN), and waiting for it would hold a stop for its length
  wait "$xvfb" ${lub:+"$lub"} 2>/dev/null || true
}
trap finish EXIT

echo "$repo/build-release-linux/lub $entry --backend $backend (DISPLAY=$DISPLAY, LUB_TCS=$LUB_TCS)" >"$proof/os-input.command"
(cd "$run/game" && exec "${OWN[@]}" "$repo/build-release-linux/lub" "$entry" --backend "$backend" \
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
# The window shows before the game's first frame; wait for the build ("tcs: <path>.tcsb ready").
# A failed build leaves lub running and watching for a fix, so this waits only up to a deadline
waited=0
until grep -q '\.tcsb ready' "$proof/os-input.stderr" 2>/dev/null; do
  kill -0 "$lub" 2>/dev/null || { echo "os-input: lub ended before the game was built (see $proof/os-input.stderr)" >&2; exit 1; }
  [ "$waited" -lt "$((ready_timeout * 2))" ] || { echo "os-input: the game was not built in $ready_timeout s (see $proof/os-input.stderr)" >&2; exit 1; }
  sleep 0.5; waited=$((waited + 1))
done
sleep 2
xdotool windowactivate --sync "$win" >/dev/null 2>&1 || true
xdotool windowfocus --sync "$win"

# One step of the script, with a deadline: a step that blocks (xdotool search --sync on a window that never comes)
# must not keep the run alive
step() {
  ( exec "${OWN[@]}" "$@" ) &
  local p=$! i=0 rc=0
  while kill -0 "$p" 2>/dev/null && [ "$i" -lt "$((step_timeout * 10))" ]; do sleep 0.1; i=$((i + 1)); done
  if kill -0 "$p" 2>/dev/null; then
    kill -9 "$p"; wait "$p" 2>/dev/null || true
    echo "os-input: step did not end in $step_timeout s: $*" >&2; exit 1
  fi
  wait "$p" || rc=$?
  [ "$rc" = 0 ] || { echo "os-input: step failed (exit $rc): $*" >&2; exit 1; }
}

while IFS= read -r line || [ -n "$line" ]; do
  case "$line" in
    ''|'#'*) continue ;;
    sleep\ *) step sleep "${line#sleep }"; continue ;;
    screenshot\ *) step import -window root "$proof/${line#screenshot }.png"; continue ;;
  esac
  # Words split on blanks, with no globs and no quotes, so the line is what xdotool gets
  read -ra args <<<"${line//WINDOW/$win}"
  case "${args[0]}" in
    # They start processes of their own that would outlive the run
    exec|behave|behave_screen_edge) echo "os-input: xdotool ${args[0]} is not allowed in a script" >&2; exit 1 ;;
  esac
  step xdotool "${args[@]}"
  sleep 0.2
done <"$script"

sleep 1
stopped=0
if kill -0 "$lub" 2>/dev/null; then echo "os-input: lub still running after the script; stopping it"; stop_lub; stopped=1; fi
wait "$lub" && code=0 || code=$?
lub=""
echo "$proof/os-input.stdout: lub exit $code"
# A game the script did not end is not a pass, whatever lub's exit code after the stop
[ "$stopped" = 0 ] && [ "$code" = 0 ]
