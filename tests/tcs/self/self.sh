#!/bin/bash
# tests/tcs/self/self.sh: tcs reads its own source on .NET, as the C that it made of itself, and on the tcs VM. All three have to write the
# same C and the same module, and to format its source in the same way.
#
# CC and CFLAGS say how the C is built. LUB_TCS is the .NET tcs to use (scripts/build-tcs-dotnet.sh). What is built and written stays in
# build-tcs-self/, or in OUT.
set -euo pipefail
cd "$(dirname "$0")/../../.."
out=${OUT:-build-tcs-self}
mkdir -p "$out"
tcs=${LUB_TCS:-$(scripts/build-tcs-dotnet.sh)}
runtime=src/tcs-runtime
sources=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs; do sources+=(--lib "$file"); done
own=()
for file in $(find src/tcs -mindepth 2 -maxdepth 2 -name '*.cs' -not -path '*/dotnet/*' | LC_ALL=C sort); do own+=("$file"); done
sources+=("${own[@]}")

$tcs c "$out/tcs.c" "${sources[@]}"
$tcs vm "$out/tcs.tcsb" "${sources[@]}"

compile="${CC:-gcc} -std=c17 -Wall -Wextra ${CFLAGS:--O2 -Werror} -ffp-contract=off -I $runtime"
c=("$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c)
$compile -o "$out/tcs" "$out/tcs.c" tests/tcs/self/host.c "${c[@]}" -lm
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake
$compile -std=gnu17 -fno-strict-aliasing -w -DHOST_VM -I src/tcs-vm -o "$out/tcs-on-vm" tests/tcs/self/host.c src/tcs-vm/vm_*.c "$out/vm_library.c" "${c[@]}" -lm

# `tcs format` writes a file anew only where its white space is crooked. Here no line of the source is indented any more, and a file with a mistake
# in its grammar has to stay as it is.
mistake='class A{ int b=; }'
format() { # what runs tcs, the directory for the files, which has no others then
  rm -rf "$2"
  mkdir -p "$2"
  for file in "${own[@]}"; do sed 's/^ *//' "$file" >"$2/${file//\//-}"; done
  $1 format "$2"/*.cs
  echo "$mistake" >"$out/mistake.cs"
  code=0
  $1 format "$out/mistake.cs" 2>/dev/null || code=$?
  [[ $code == 1 && $(<"$out/mistake.cs") == "$mistake" ]]
}
format "$tcs" "$out/formatted"
# Nothing goes over more than one line there, so the rules alone put every line back
cmp src/tcs/Cli/Main.cs "$out/formatted/src-tcs-Cli-Main.cs"

same() { # what runs tcs, how it is called here
  # What an earlier tcs wrote must not pass for what this one did not write
  rm -f "$out"/again.*
  $1 c "$out/again.c" "${sources[@]}"
  $1 vm "$out/again.tcsb" "${sources[@]}"
  cmp "$out/tcs.c" "$out/again.c"
  cmp "$out/tcs.tcsb" "$out/again.tcsb"
  format "$1" "$out/formatted again"
  diff -r "$out/formatted" "$out/formatted again"
  echo "$2: the same as on .NET"
}
same "$out/tcs" "tcs in C"
same "$out/tcs-on-vm $out/tcs.tcsb" "tcs on the tcs VM"
