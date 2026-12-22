#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

usage() {
  cat <<'EOT'
Usage: scripts/tcs-lib-test.sh [--count N] [--all-floats]

Tests the standard library of TinyC#:
  - chapter 19 of docs/tcs/language.md names what src/tcs-system declares
  - .NET and C give the same bits, with every C compiler of gcc and clang that
    is there, under the address and undefined behaviour sanitizers
  - tests/tcs/run/lib-*.cs print on .NET what stands next to them

--count N       about N calls of each function of one float (default 2000000)
--all-floats    every bit pattern of a float instead, without the sanitizers.
                Takes long
EOT
}

count=2000000
all_floats=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    -h|--help) usage; exit 0 ;;
    --count) count="$2"; shift 2 ;;
    --all-floats) all_floats=true; shift ;;
    *) echo "unknown arg: $1" >&2; usage >&2; exit 2 ;;
  esac
done

out="$repo_root/build-tcs-lib"
mkdir -p "$out"
dotnet build tests/tcs/library -c Release -v quiet -nologo -clp:NoSummary
library="$repo_root/tests/tcs/library/bin/Release/net11.0/library"

"$library" names src/tcs-system docs/tcs/language.md
"$library" calls src/tcs-system >"$out/library_calls.c"

build_c() { # <directory> <compiler> <sanitize>
  cmake -S tests/tcs/c -B "$out/$1" -G Ninja -DCMAKE_C_COMPILER="$2" -DTCS_SANITIZE="$3" -DCMAKE_BUILD_TYPE=Release \
    -DTCS_LIBRARY_CALLS="$out/library_calls.c" >/dev/null
  cmake --build "$out/$1" -j 4 --target library_test | grep -E "warning|error|FAILED" && return 1
  return 0
}

if $all_floats; then
  build_c plain "${CC:-cc}" OFF
  parts=16
  for ((from = 0; from < parts; from += 4)); do
    running=()
    for ((part = from; part < from + 4; part++)); do
      "$library" floats "$part" "$parts" | "$out/plain/library_test" &
      running+=("$!")
    done
    for one in "${running[@]}"; do wait "$one"; done
  done
  exit 0
fi

compared=false
for compiler in gcc clang; do
  command -v "$compiler" >/dev/null || continue
  compared=true
  build_c "$compiler" "$compiler" ON
  echo "$compiler:"
  "$library" cases src/tcs-system "$count" | "$out/$compiler/library_test"
done
$compared || { echo "neither gcc nor clang is there" >&2; exit 1; }

for program in tests/tcs/run/lib-*.cs; do
  name="$(basename "$program" .cs)"
  mkdir -p "$out/run/$name"
  cat >"$out/run/$name/$name.csproj" <<EOT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$repo_root/$program" />
  </ItemGroup>
  <Import Project="$repo_root/src/tcs-system/tcs-system.props" />
</Project>
EOT
  dotnet build "$out/run/$name" -c Release -v quiet -nologo -clp:NoSummary
  "$out/run/$name/bin/Release/net11.0/$name" >"$out/run/$name/output.txt"
  diff -u "${program%.cs}.txt" "$out/run/$name/output.txt"
  echo "$name: as expected"
done
