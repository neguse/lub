#!/usr/bin/env bash
# Checks that the specification of TinyC# (docs/tcs) leaves out nothing of the C# standard and of the C# compiler, and that the examples of
# tests/tcs agree with what it says (tools/tcs-spec).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
if [[ ! -f "$root/third_party/csharpstandard/standard/README.md" ]]; then
  echo "third_party/csharpstandard is not here: git submodule update --init third_party/csharpstandard" >&2
  exit 1
fi
# A native program cannot read an MSYS path
if command -v cygpath >/dev/null 2>&1; then
  root="$(cygpath -m "$root")"
fi
dll="$root/build-tcs-spec/tcs-spec.dll"
if [[ ! -f "$dll" || -n "$(find "$root/tools/tcs-spec" "$root/Directory.Build.props" "$root/global.json" \( -name bin -o -name obj \) -prune -o -type f -newer "$dll" -print -quit)" ]]; then
  if ! log="$(dotnet build "$root/tools/tcs-spec" -c Release -nologo -v q -o "$root/build-tcs-spec" 2>&1)"; then
    printf '%s\n' "$log" >&2
    exit 1
  fi
  # A build that finds nothing to do leaves the old time on the file
  touch "$dll"
fi
exec dotnet "$dll" "$root"
