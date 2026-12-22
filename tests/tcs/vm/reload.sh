#!/bin/bash
# tests/tcs/vm/reload.sh [arguments of rows]: edits running programs and looks at what becomes of their state.
#
# First the rules of docs/tcs/language.md, chapter 16, one by one: rules/*.txt say what the writer is told and what the game prints then. After
# that rows of random edits of the programs in tests/tcs/run, where every step has to do what a program does that was never edited (reload.c).
# steps/Steps.cs has the arguments:
#   tests/tcs/vm/reload.sh --edits 100 --rows 3 --seed 7 Objects
#
# CC and CFLAGS say how the C is built. JOBS is how many rows go at once.
set -uo pipefail
cd "$(dirname "$0")/../../.."
out=${OUT:-$(mktemp -d)}
jobs=${JOBS:-4}
mkdir -p "$out"/{objects,rules,rows}
rm -f "$out"/{rules,rows}/*
runtime=src/tcs-runtime
export ASAN_OPTIONS=allocator_may_return_null=1

dotnet build tests/tcs/vm/steps -c Release -nologo -v q -o "$out/steps" >"$out/steps.log" 2>&1 || {
  grep -E "error" "$out/steps.log" | sort -u | head -20
  exit 1
}
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake || exit 1
compile="${CC:-gcc} -std=gnu17 -Wall -Wextra ${CFLAGS:--O1 -g -fsanitize=address,undefined -fno-sanitize-recover=all} -ffp-contract=off -fno-strict-aliasing"
printf '%s\n' tests/tcs/vm/reload.c tests/tcs/run/engine.c src/tcs-vm/vm_*.c "$out/vm_library.c" "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c |
  xargs -P "$jobs" -I{} sh -c "$compile -I src/tcs-vm -I $runtime -c -o $out/objects/\$(basename {} .c).o {}" || exit 1
$compile -o "$out/reload" "$out"/objects/*.o -lm || exit 1

failed=0
dotnet "$out/steps/tcs-vm-tests.dll" rules . "$out/rules" || failed=1
for expected in "$out"/rules/*.expected; do
  name=${expected%.expected}
  "$out/reload" -v "$name.steps" >"$name.got" 2>&1
  cmp -s "$expected" "$name.got" && continue
  echo "FAIL $(basename "$name"): $(cat "$name.title")"
  diff "$expected" "$name.got" | head -20
  failed=1
done
echo "$(ls "$out"/rules/*.expected | wc -l) rules"

dotnet "$out/steps/tcs-vm-tests.dll" rows . "$out/rows" "$@" || exit 1
one() {
  "$1" "$2" >"$2.got" 2>&1 && exit 0
  echo "FAIL $(basename "$2" .steps)"
  head -c 3000 "$2.got"
  exit 1
}
export -f one
ls "$out"/rows/*.steps | xargs -P "$jobs" -I{} bash -c "one $out/reload {}" || failed=1
echo "$(ls "$out"/rows/*.steps | wc -l) rows"
exit $failed
