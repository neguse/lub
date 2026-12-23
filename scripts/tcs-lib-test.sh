#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

usage() {
  cat <<'EOT'
Usage: scripts/tcs-lib-test.sh [--count N] [--all-floats] | --write-chapter

Tests the standard library of TinyC#:
  - the tables in chapter 19 of docs/tcs/language.md have what src/tcs-system
    declares, and what its /// say
  - .NET and C give the same bits, with every C compiler of gcc and clang that
    is there, under the address and undefined behaviour sanitizers
  - tests/tcs/run/lib-*.cs print on .NET what stands next to them, one of them
    also trimmed and compiled ahead of time, and in C the same as on .NET
  - tcs-system.props makes the C# compiler refuse what TinyC# refuses

--count N       about N calls of each function of one float (default 2000000)
--all-floats    every bit pattern of a float instead, without the sanitizers.
                Takes long
--write-chapter only writes the tables of chapter 19 anew
EOT
}

count=2000000
all_floats=false
write_chapter=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    -h|--help) usage; exit 0 ;;
    --count) count="$2"; shift 2 ;;
    --all-floats) all_floats=true; shift ;;
    --write-chapter) write_chapter=true; shift ;;
    *) echo "unknown arg: $1" >&2; usage >&2; exit 2 ;;
  esac
done

out="$repo_root/build-tcs-lib"
mkdir -p "$out"

quietly() { # what it says is shown only when it fails
  "$@" >"$out/log.txt" 2>&1 || {
    cat "$out/log.txt" >&2
    return 1
  }
}

quietly dotnet build tests/tcs/library -c Release -nologo
library="$repo_root/tests/tcs/library/bin/Release/net11.0/library"

if $write_chapter; then exec "$library" chapter src/tcs-system docs/tcs/language.md --write; fi
"$library" chapter src/tcs-system docs/tcs/language.md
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

write_project() { # <directory> <source file>
  mkdir -p "$1"
  cat >"$1/$(basename "$1").csproj" <<EOT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$repo_root/$2" />
  </ItemGroup>
  <Import Project="$repo_root/src/tcs-system/tcs-system.props" />
</Project>
EOT
}

for expected in tests/tcs/run/lib-*.txt; do
  name="$(basename "$expected" .txt)"
  write_project "$out/run/$name" "tests/tcs/run/$name.cs"
  quietly dotnet build "$out/run/$name" -c Release -nologo
  "$out/run/$name/bin/Release/net11.0/$name" >"$out/run/$name/output.txt"
  diff -u "$expected" "$out/run/$name/output.txt"
  echo "$name: as expected"
done

# The same programs, and the wrong uses of the library, through C.
names=()
for program in tests/tcs/run/lib-*.cs; do names+=("$(basename "$program" .cs)"); done
variants=()
for compiler in gcc clang; do ! command -v "$compiler" >/dev/null || variants+=("$compiler-check"); done
OUT="$out/run-c" VARIANTS="${variants[*]}" tests/tcs/run/run.sh "${names[@]}"

# As a game is handed out: trimmed, and compiled ahead of time.
quietly dotnet publish "$out/run/lib-rest" -c Release -nologo --use-current-runtime --self-contained -p:PublishTrimmed=true \
  -p:PublishReadyToRun=true -o "$out/published"
"$out/published/lib-rest" >"$out/published/output.txt"
diff -u tests/tcs/run/lib-rest.txt "$out/published/output.txt"
echo "lib-rest, trimmed and ReadyToRun: as expected"

write_project "$out/refused" tests/tcs/props/refused.cs
if dotnet build "$out/refused" -nologo >"$out/refused/errors.txt" 2>&1; then
  echo "tests/tcs/props/refused.cs builds" >&2
  exit 1
fi
for kind in '!error' '?warning'; do
  diff -u <(grep -n "//[${kind:0:1}]\$" tests/tcs/props/refused.cs | cut -d: -f1) \
    <(sed -n "s/.*refused\.cs(\([0-9]*\),[0-9]*): ${kind:1}.*/\1/p" "$out/refused/errors.txt" | sort -nu)
done
echo "refused.cs: an error or a warning in every marked line and no other"
