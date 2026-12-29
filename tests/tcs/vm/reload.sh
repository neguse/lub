#!/bin/bash
# tests/tcs/vm/reload.sh [arguments of rows]: edits running programs and looks at what becomes of their state.
#
# First the rules of docs/tcs/language.md, chapter 16, one by one: rules/*.txt say what the writer is told and what the game prints then. After
# that rows of random edits of the programs in tests/tcs/run, where every step has to do what a program does that was never edited (reload.c).
# steps/Steps.cs has the arguments:
#   tests/tcs/vm/reload.sh --edits 100 --rows 3 --seed 7 Objects
#
# A row takes --edits times the bytes of a whole program, which is some MB with 40 edits. It is deleted when it went well, so `out` never
# holds more than JOBS of them beside those that failed.
#
# CC, CFLAGS, JOBS and OUT are those of build.sh.
set -uo pipefail
cd "$(dirname "$0")/../../.."
. tests/tcs/vm/build.sh
$compile -o "$out/reload" tests/tcs/vm/reload.c tests/tcs/run/engine.c "$out"/objects/*.o -lm || exit 1

failed=0
rule() { "$out/reload" -v "$1.steps"; }
cases rules rule || failed=1

mkdir -p "$out/rows"
rm -f "$out"/rows/*
dotnet "$out/steps/tcs-vm-tests.dll" rows . "$out/rows" --check "$out/reload" --jobs "$jobs" "$@" || failed=1
exit $failed
