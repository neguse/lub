#!/bin/bash
# tests/tcs/vm/debug.sh: watches programs, pauses them and looks into them, as lider and its debugger do (debug.c). debug/*.txt say what is done and
# what is seen then. Each runs a second time with everything collected after each call.
#
# CC, CFLAGS, JOBS and OUT are those of build.sh.
set -uo pipefail
cd "$(dirname "$0")/../../.."
. tests/tcs/vm/build.sh
$compile -o "$out/debug-c" tests/tcs/vm/debug.c "$out"/objects/*.o -lm || exit 1

failed=0
plain() { "$out/debug-c" "$1.steps" "$1.expected"; }
stressed() { "$out/debug-c" -s "$1.steps" "$1.expected"; }
cases debug plain || failed=1
cases debug stressed || failed=1
exit $failed
