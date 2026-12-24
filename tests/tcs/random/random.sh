#!/usr/bin/env bash
# tests/tcs/random/random.sh: writes random programs and runs each on .NET, on the VM and as C, which have to print the same. What differs becomes a
# small program. Program.cs has the arguments:
#   tests/tcs/random/random.sh --seed 5000 --count 1000 --ways vm,clang
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
dll="$root/build-tcs-random/tcs-random-tests.dll"
newer() {
  find "$root/tests/tcs/random" "$root/tests/tcs/runner" "$root/src/tcs" "$root/Directory.Build.props" "$root/global.json" \
    \( -name bin -o -name obj \) -prune -o -type f -newer "$dll" -print -quit
}
if [[ ! -f "$dll" || -n "$(newer)" ]]; then
  if ! log="$(dotnet build "$root/tests/tcs/random" -c Release -nologo -v q -o "$root/build-tcs-random" 2>&1)"; then
    printf '%s\n' "$log" >&2
    exit 1
  fi
  touch "$dll"
fi
exec dotnet "$dll" "$root" "$@"
