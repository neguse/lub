#!/bin/bash
# tests/tcs/vm/damage.sh [rounds] [first round]: runs the wrong modules of steps/Wrong.cs, and then damages the programs of rules/*.txt, their
# patches and their saved states, and runs what the VM takes (damage.c). A failure says how to do that one round again.
#
# CC, CFLAGS, JOBS and OUT are those of build.sh.
set -uo pipefail
cd "$(dirname "$0")/../../.."
. tests/tcs/vm/build.sh
$compile -o "$out/damage" tests/tcs/vm/damage.c "$out"/objects/*.o -lm || exit 1

failed=0
wrong() { "$out/damage" "$1.patches"; }
cases wrong wrong || failed=1

mkdir -p "$out/damaged"
rm -f "$out"/damaged/*
dotnet "$out/steps/tcs-vm-tests.dll" rules . "$out/damaged" || exit 1
one() {
  "$1/damage" "$2" "$3" "$4" >"$2.got" 2>&1 && exit 0
  head -c 3000 "$2.got"
  grep "^FAIL" "$2.got"
  exit 1
}
export -f one
ls "$out"/damaged/*.steps | xargs -P "$jobs" -I{} bash -c "one $out {} ${2:-1} ${1:-300}" || exit 1
cat "$out"/damaged/*.got | awk '{taken += $2; refused += $4} END {print taken " taken, " refused " refused"}'
exit $failed
