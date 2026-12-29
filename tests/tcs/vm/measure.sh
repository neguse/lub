#!/bin/bash
# tests/tcs/vm/measure.sh [rounds]: how long a running program takes to become another one, with a module of the size of tcs and about 1 MB of
# state (measure/World.cs): the first load, another method, another initial value of a static, and another field of a class that is alive.
#
# CC and CFLAGS say how the C is built. What is built and written stays in build-tcs-vm-measure/, or in OUT.
set -euo pipefail
cd "$(dirname "$0")/../../.."
out=${OUT:-build-tcs-vm-measure}
mkdir -p "$out/edits"
runtime=src/tcs-runtime
dotnet build tests/tcs/vm/steps -c Release -nologo -v q -o "$out/steps" >"$out/steps.log" 2>&1 || {
  grep -E "error" "$out/steps.log" | sort -u | head -20
  exit 1
}
dotnet "$out/steps/tcs-vm-tests.dll" measure . "$out/edits"
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake
${CC:-gcc} -std=gnu17 ${CFLAGS:--O2 -g} -ffp-contract=off -fno-strict-aliasing -I src/tcs-vm -I $runtime -o "$out/measure" tests/tcs/vm/measure.c \
  src/tcs-vm/vm_*.c "$out/vm_library.c" "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c -lm
"$out/measure" "${1:-100}" "$out"/edits/{method,static,type}.steps
