#!/usr/bin/env bash
# Runs the tests of tcs in tests/tcs (tests/tcs/runner says what they are). With an argument only those whose name has it in it:
#   scripts/tcs-test.sh refuse/parse-
# A second argument n tries one in n of the edits of the examples, instead of one in 16:
#   scripts/tcs-test.sh "edits of" 1
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
if command -v cygpath >/dev/null 2>&1; then
  root="$(cygpath -m "$root")"
fi
# Not in build-tcs/: a build of tcs into that folder takes away what another build has put below it
dll="$root/build-tcs-test/tcs-tests.dll"
newer() {
  find "$root/tests/tcs/runner" "$root/src/tcs" "$root/src/tcs-system" "$root/Directory.Build.props" "$root/global.json" \
    \( -name bin -o -name obj \) -prune -o -type f -newer "$dll" -print -quit
}
if [[ ! -f "$dll" || -n "$(newer)" ]]; then
  if ! log="$(dotnet build "$root/tests/tcs/runner" -c Release -nologo -v q -o "$root/build-tcs-test" 2>&1)"; then
    printf '%s\n' "$log" >&2
    exit 1
  fi
  touch "$dll"
fi
exec dotnet "$dll" "$root" "$@"
