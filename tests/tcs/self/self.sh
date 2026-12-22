#!/bin/bash
# tests/tcs/self/self.sh: tcs reads its own source on .NET, as the C that it made of itself, and on the tcs VM. All three have to write the
# same C and the same module.
#
# CC and CFLAGS say how the C is built. LUB_TCS is the .NET tcs to use (scripts/build-tcs-dotnet.sh).
set -euo pipefail
cd "$(dirname "$0")/../../.."
out=${OUT:-$(mktemp -d)}
mkdir -p "$out"
tcs=${LUB_TCS:-$(scripts/build-tcs-dotnet.sh)}
runtime=src/tcs-runtime
sources=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs; do sources+=(--lib "$file"); done
for file in $(find src/tcs -name '*.cs' -not -path '*/dotnet/*' -not -path '*/bin/*' -not -path '*/obj/*' | LC_ALL=C sort); do sources+=("$file"); done

$tcs c "$out/tcs.c" "${sources[@]}"
$tcs vm "$out/tcs.tcsb" "${sources[@]}"

compile="${CC:-gcc} -std=c17 -Wall -Wextra ${CFLAGS:--O2 -Werror} -ffp-contract=off -I $runtime"
c=("$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c)
$compile -o "$out/tcs" "$out/tcs.c" tests/tcs/self/host.c "${c[@]}" -lm
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake
$compile -std=gnu17 -fno-strict-aliasing -w -DHOST_VM -I src/tcs-vm -o "$out/tcs-on-vm" tests/tcs/self/host.c src/tcs-vm/vm_*.c "$out/vm_library.c" "${c[@]}" -lm

same() { # what runs tcs, how it is called here
  $1 c "$out/again.c" "${sources[@]}"
  $1 vm "$out/again.tcsb" "${sources[@]}"
  cmp "$out/tcs.c" "$out/again.c"
  cmp "$out/tcs.tcsb" "$out/again.tcsb"
  echo "$2: the same as on .NET"
}
same "$out/tcs" "tcs in C"
same "$out/tcs-on-vm $out/tcs.tcsb" "tcs on the tcs VM"
