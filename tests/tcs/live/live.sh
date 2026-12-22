#!/usr/bin/env bash
# tests/tcs/live/live.sh: takes programs through rows of random edits, and asks after each edit whether a Binder that has seen all of them says
# what a new one says. Program.cs has the arguments:
#   tests/tcs/live/live.sh --edits 500 --rows 3 run/Objects
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
if command -v cygpath >/dev/null 2>&1; then
  root="$(cygpath -m "$root")"
fi
dll="$root/build-tcs-live/tcs-live-tests.dll"
newer() {
  find "$root/tests/tcs/live" "$root/src/tcs" "$root/src/tcs-system" "$root/Directory.Build.props" "$root/global.json" \
    \( -name bin -o -name obj \) -prune -o -type f -newer "$dll" -print -quit
}
if [[ ! -f "$dll" || -n "$(newer)" ]]; then
  if ! log="$(dotnet build "$root/tests/tcs/live" -c Release -nologo -v q -o "$root/build-tcs-live" 2>&1)"; then
    printf '%s\n' "$log" >&2
    exit 1
  fi
  touch "$dll"
fi
exec dotnet "$dll" "$root" "$@"
