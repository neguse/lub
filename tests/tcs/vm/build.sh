# Is read by reload.sh, debug.sh and damage.sh, which stand in the root of the repository then. Builds steps/Steps.cs and all C but the one with
# main, and leaves `out`, `jobs`, `compile`, which turns C into a program with $out/objects/*.o, and `cases`.
#
# CC and CFLAGS say how the C is built, with the sanitizers when nothing is said. JOBS is how many go at once. What is built and written stays in
# build-tcs-reload/, build-tcs-debug/ or build-tcs-damage/, or in OUT.
out=${OUT:-build-tcs-$(basename "$0" .sh)}
jobs=${JOBS:-4}
runtime=src/tcs-runtime
mkdir -p "$out/objects"
rm -f "$out"/objects/*
export ASAN_OPTIONS=allocator_may_return_null=1

dotnet build tests/tcs/vm/steps -c Release -nologo -v q -o "$out/steps" >"$out/steps.log" 2>&1 || {
  grep -E "error" "$out/steps.log" | sort -u | head -20
  exit 1
}
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake || exit 1
compile="${CC:-gcc} -std=gnu17 -Wall -Wextra ${CFLAGS:--O1 -g -fsanitize=address,undefined -fno-sanitize-recover=all} -ffp-contract=off -fno-strict-aliasing -I src/tcs-vm -I $runtime"
printf '%s\n' src/tcs-vm/vm_*.c "$out/vm_library.c" "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c |
  xargs -P "$jobs" -I{} sh -c "$compile -c -o $out/objects/\$(basename {} .c).o {}" || exit 1

# cases <kind> <command>...: writes the cases of tests/tcs/vm/<kind>, and compares what `<command> <case>` prints with what stands there.
cases() {
  local kind=$1 failed=0 count=0 expected name
  shift
  mkdir -p "$out/$kind"
  rm -f "$out/$kind"/*
  dotnet "$out/steps/tcs-vm-tests.dll" "$kind" . "$out/$kind" || failed=1
  for expected in "$out/$kind"/*.expected; do
    name=${expected%.expected}
    count=$((count + 1))
    "$@" "$name" >"$name.got" 2>&1
    cmp -s "$expected" "$name.got" && continue
    echo "FAIL $(basename "$name"): $(cat "$name.title")"
    diff "$expected" "$name.got" | head -20
    failed=1
  done
  echo "$count $kind"
  return $failed
}
