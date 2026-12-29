#!/bin/bash
# tests/tcs/live/measure.sh [edits of each kind] [part of a kind]: how long tcs in C needs for each step of a save, with tcs itself as the program that is
# edited. The program that measures (measure/) is TinyC# and drives a Session.
#
# CC and CFLAGS say how the C is built. LUB_TCS is the .NET tcs to use (scripts/build-tcs-dotnet.sh). What is built and written
# stays in build-tcs-live-measure/, or in OUT.
set -euo pipefail
cd "$(dirname "$0")/../../.."
out=${OUT:-build-tcs-live-measure}
mkdir -p "$out"
tcs=${LUB_TCS:-$(scripts/build-tcs-dotnet.sh)}
runtime=src/tcs-runtime
library=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs; do library+=(--lib "$file"); done
sources=()
for file in $(find src/tcs -mindepth 2 -maxdepth 2 -name '*.cs' -not -path '*/dotnet/*' | LC_ALL=C sort); do sources+=("$file"); done
measure=()
for file in "${sources[@]}"; do case $file in src/tcs/Cli/Host.ref.cs | src/tcs/Cli/Sources.cs) measure+=("$file") ;; src/tcs/Cli/*) ;; *) measure+=("$file") ;; esac; done

$tcs c "$out/measure.c" "${library[@]}" "${measure[@]}" tests/tcs/live/measure/*.cs
${CC:-gcc} -std=gnu17 ${CFLAGS:--O2 -g} -ffp-contract=off -I $runtime -o "$out/measure" "$out/measure.c" tests/tcs/live/measure/host.c "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c -lm
"$out/measure" "${1:-20}" "${2:-}" "${library[@]}" "${sources[@]}"
