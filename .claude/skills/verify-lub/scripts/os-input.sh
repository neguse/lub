#!/usr/bin/env bash
# Linux only: run lub with a window on a private Xvfb display and send real X input with xdotool,
# so the input goes the way a player's does (X server -> SDL -> OnEvent / Input.*), which --control skips.
#   os-input.sh <run> <xdotool script> [<backend>]
# Each line of the script is either the arguments of one xdotool command (WINDOW is replaced by lub's window; split on
# blanks, no quotes or globs), or "sleep <seconds>", or "screenshot <name>" (the screen to <run>/proof/<name>.png);
# blank lines and "#" lines are skipped. Each line may take OS_INPUT_STEP_TIMEOUT seconds (default 60).
# Writes <run>/proof/os-input.stdout (what the game printed), os-input.stderr and os-input.command (how lub was started).
set -euo pipefail
# A shell started with SIGINT and SIGQUIT ignored (a background job of another script) could not trap them below
if [ -z "${OS_INPUT_SIGNALS:-}" ]; then
  export OS_INPUT_SIGNALS=1
  exec env --default-signal=INT,QUIT "$0" "$@"
fi
# The work runs in its own user, mount, pid and network namespaces: when they end, the kernel ends everything in them,
# whatever it forked, and the X display there (an abstract socket) is seen by nothing outside, so it can never take or
# serve the user's display or another run's. This outer shell owns one process, unshare, whose death ends them all:
# setpriv ties it to this shell (SIGKILL included), and the sh checks this shell is still its parent after that, as a
# shell killed before the prctl would leave it running. A stop signal here kills it at once
if [ -z "${OS_INPUT_IN_NS:-}" ]; then
  # A descriptor the caller left open (a directory under /run/user) would be a way out of the namespace below
  for fd in /proc/$$/fd/*; do
    n="${fd##*/}"
    if [ "$n" -gt 2 ]; then eval "exec $n>&-"; fi
  done
  # /tmp is replaced inside, so a checkout there would vanish
  case "$(cd "$(dirname "$0")" && pwd -P)/" in /tmp/*) echo "os-input: the checkout must not be under /tmp" >&2; exit 1 ;; esac
  # The xdotool script may live in /tmp too, so it goes into the run first
  run_dir="$(cd "${1:?usage: os-input.sh <run> <xdotool script> [<backend>]}" && pwd)"
  [ "${2:?usage: os-input.sh <run> <xdotool script> [<backend>]}" -ef "$run_dir/xdg/os-input.xdo" ] ||
    cp "$2" "$run_dir/xdg/os-input.xdo"
  export OS_INPUT_IN_NS=1 OS_INPUT_UID="$(id -u)" OS_INPUT_GID="$(id -g)"
  setpriv --pdeathsig KILL sh -c '[ "$PPID" = "$0" ] || exit 1; exec "$@"' "$$" \
    unshare --map-root-user --mount --pid --net --kill-child "$0" "$run_dir" "$run_dir/xdg/os-input.xdo" "${@:3}" &
  ns=$!
  stop() { kill -9 "$ns" 2>/dev/null; exit "$1"; }
  trap 'stop 129' HUP; trap 'stop 130' INT; trap 'stop 131' QUIT; trap 'stop 138' USR1; trap 'stop 140' USR2
  trap 'stop 142' ALRM; trap 'stop 143' TERM
  rc=0
  wait "$ns" || rc=$?
  exit "$rc"
fi
# The network namespace hides only abstract sockets. The user's sockets on the filesystem stay reachable: the X
# sockets and locks in /tmp (a client whose display went away falls back to them) and the session bus and Wayland in
# /run/user/<uid> (lub talks to the bus: a screensaver inhibit). Each gets a private, empty tmpfs here (root inside
# maps to the user outside, so files written in the run stay theirs), and the variables pointing at them go
# The rest runs as the user in a nested user and mount namespace: the mounts above are locked there, so nothing in
# the run can unmount them, and nothing runs as root
if [ -z "${OS_INPUT_LOCKED:-}" ]; then
  unset XAUTHORITY DBUS_SESSION_BUS_ADDRESS PULSE_SERVER
  mount -t tmpfs tmpfs /tmp
  if [ -d "/run/user/$OS_INPUT_UID" ]; then mount -t tmpfs tmpfs "/run/user/$OS_INPUT_UID"; fi
  # No input or sound device of the machine is even opened, and nothing lands in its shared memory: SDL opens each
  # input device to read its id, and a windowed lub plays sound through PulseAudio, ALSA or JACK (/dev/shm), which
  # with all of these empty falls back to the null device. /run/pulse is the socket of a system-wide PulseAudio
  for d in /dev/input /dev/snd /dev/shm /run/pulse; do if [ -d "$d" ]; then mount -t tmpfs tmpfs "$d"; fi; done
  export OS_INPUT_LOCKED=1
  exec unshare --user --map-user="$OS_INPUT_UID" --map-group="$OS_INPUT_GID" --mount "$0" "$@"
fi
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
  # Spelled out, not [1-9], which a locale can widen; six digits keep the arithmetic far from overflow
  [[ "$t" =~ ^[123456789][0123456789]{0,5}$ ]] || { echo "os-input: OS_INPUT_READY_TIMEOUT and OS_INPUT_STEP_TIMEOUT are whole seconds, not '$t'" >&2; exit 1; }
done

unset WAYLAND_DISPLAY WAYLAND_SOCKET
export XDG_RUNTIME_DIR="$run/xdg"
# With no address, libdbus falls back to X11 autolaunch while DISPLAY is set: where libdbus is built with it (Debian,
# Ubuntu) and dbus-launch is installed, SDL's session bus connect would start a dbus-daemon and write
# ~/.dbus/session-bus/. An address that is no socket fails the connect instead
export DBUS_SESSION_BUS_ADDRESS="unix:path=/dev/null"
# The .NET debug pipes, the caches and the game's save/ stay in the run, as with drive.py (a caller's TMPDIR may
# point outside /tmp)
export TMPDIR="$run/xdg/tmp" XDG_CACHE_HOME="$run/xdg/cache" XDG_DATA_HOME="$run/xdg/data"
# tcs's .NET would otherwise load its LTTng tracer where installed, which talks to the lttng session daemon
export DOTNET_LTTng=0
# Input comes only from the xdotool script: attached gamepads are ignored and hidraw is left alone
export SDL_GAMECONTROLLER_IGNORE_DEVICES_EXCEPT=0x0000/0x0000 SDL_JOYSTICK_HIDAPI=0
# Only the Xvfb here: if it cannot be reached, SDL must fail rather than try KMSDRM on the machine's real GPU
export SDL_VIDEO_DRIVER=x11
# Always this checkout's tcs and cs-lib, as drive.py does
export LUB_TCS="dotnet $repo/build-tcs/tcs.dll" LUB_CS_LIB="$repo/cs-lib"

# Stop signals go to the outer shell, which ends the namespace; the trap below is the polite end of a run that
# finishes, which lets lub end with its own exit code

# Only the abstract socket, which is this namespace's own, so Xvfb writes nothing to /tmp/.X11-unix. -noreset: the
# window search connects and leaves, and the reset that follows would drop lub while it connects. No GLX: lub draws
# with lavapipe, and Xvfb's GLX would open the machine's real GPU
(cd "$run/xdg" && exec Xvfb -displayfd 5 -screen 0 1280x720x24 -nolisten tcp -nolisten unix -noreset -extension GLX \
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
  # Only these two: a running step dies with the namespace, and waiting for it would hold a stop for its length
  wait "$xvfb" ${lub:+"$lub"} 2>/dev/null || true
}
trap finish EXIT

echo "$repo/build-release-linux/lub $entry --backend $backend (DISPLAY=$DISPLAY, LUB_TCS=$LUB_TCS)" >"$proof/os-input.command"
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
  "$@" </dev/null &
  local p=$! i=0 rc=0
  while kill -0 "$p" 2>/dev/null && [ "$i" -lt "$((step_timeout * 10))" ]; do sleep 0.1; i=$((i + 1)); done
  if kill -0 "$p" 2>/dev/null; then
    kill -9 "$p" 2>/dev/null; wait "$p" 2>/dev/null || true
    echo "os-input: step did not end in $step_timeout s: $*" >&2; exit 1
  fi
  wait "$p" || rc=$?
  [ "$rc" = 0 ] || { echo "os-input: step failed (exit $rc): $*" >&2; exit 1; }
}

while IFS= read -r line || [ -n "$line" ]; do
  # Words split on blanks (a CRLF file too), with no globs and no quotes, so the line is what the command gets
  read -ra args <<<"${line%$'\r'}" || true
  [ "${#args[@]}" -gt 0 ] || continue
  case "${args[0]}" in
    '#'*) continue ;;
    sleep) step sleep "${args[@]:1}" ;;
    screenshot) step import -window root "$proof/${args[*]:1}.png" ;;
    *) step xdotool "${args[@]//WINDOW/$win}"; sleep 0.2 ;;
  esac
done <"$script"

sleep 1
stopped=0
if kill -0 "$lub" 2>/dev/null; then echo "os-input: lub still running after the script; stopping it"; stop_lub; stopped=1; fi
wait "$lub" 2>/dev/null && code=0 || code=$?
lub=""
echo "$proof/os-input.stdout: lub exit $code"
# A game the script did not end is not a pass, whatever lub's exit code after the stop
[ "$stopped" = 0 ] && [ "$code" = 0 ]
