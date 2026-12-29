#!/bin/bash
# tests/tcs/run/run.sh [names ...]: each program here (or those named) on .NET, through C and on the tcs VM, which have to say the same. Where
# there is a .txt beside the program, it is what .NET has to say: in one run, or in all of them where the program says how many it needs.
#
# It runs in every way that VARIANTS names, and a warning of the C compiler counts as a failure:
#   gcc clang                -O2
#   gcc-check clang-check    with the address and the undefined behavior sanitizer; the memory ends at one place after the other as well.
#                            gcc has -O1. clang has -O0, which leaves in everything that the C says
#   cl                       -O2, with MSVC (tests/tcs/cl.sh)
#   emcc                     -O2, and node runs it
#   vm vm-check vm-cl        the tcs VM, built like gcc, like gcc-check and like cl
# LUB_TCS is the tcs to use (scripts/build-tcs-dotnet.sh). What is built and written stays in build-tcs-run/, or in OUT.
set -u
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
src=$root/src
runtime=$src/tcs-runtime
out=${OUT:-$root/build-tcs-run}
mkdir -p "$out"
tcs=${LUB_TCS:-$("$root/scripts/build-tcs-dotnet.sh")} || exit 1
libraries=()
for file in "$src"/tcs-system/*.cs "$src"/tcs-system/tcs/*.cs "$here"/*.ref.cs; do libraries+=(--lib "$file"); done

flags="-std=c17 -Wall -Wextra -Werror -ffp-contract=off -I $runtime"
emcc_link="-sALLOW_MEMORY_GROWTH -sEXIT_RUNTIME"
checks="-g -fsanitize=address,undefined -fno-sanitize-recover=all"
compile() { # variant, C files
  local variant=$1
  shift
  case $variant in
    gcc | vm) gcc $flags -O2 "$@" ;;
    clang) clang $flags -O2 "$@" ;;
    gcc-check | vm-check) gcc $flags -O1 $checks "$@" ;;
    clang-check) clang $flags -O0 $checks "$@" ;;
    cl | vm-cl) "$here/../cl.sh" $flags -O2 "$@" ;;
    emcc) emcc $flags -O2 "$@" ;;
    *) echo "no such variant: $variant" && return 1 ;;
  esac
}

# macOS has no timeout
within() { if command -v timeout >/dev/null; then timeout "$@"; else shift && "$@"; fi; }

variants=${VARIANTS:-gcc vm}
(cd "$here/dotnet" && dotnet build -c Release -v q -o "$out/dotnet" >"$out/dotnet.log" 2>&1) || {
  grep -E "error" "$out/dotnet.log" | sort -u | head -20
  exit 1
}
for variant in $variants; do
  # Every .o that lies there is linked, so none of an earlier run may stay
  rm -rf "$out/$variant"
  mkdir -p "$out/$variant"
  for file in "$here"/{host,engine}.c "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c; do
    compile "$variant" -c -o "$out/$variant/$(basename "$file" .c).o" "$file" || exit 1
  done
  if [[ $variant == vm* ]]; then
    cmake -DSYSTEM="$src/tcs-system" -DOUT="$out/$variant/vm_library.c" -P "$src/tcs-vm/library.cmake" || exit 1
    compile "$variant" -DHOST_VM -c -o "$out/$variant/host.o" -I "$src/tcs-vm" "$here/host.c" || exit 1
    # The VM reads a register as whatever its instruction says, and jumps to where its tables say: gcc has to allow both.
    # Its warnings are looked at where it is built.
    compile "$variant" -std=gnu17 -fno-strict-aliasing -w -o "$out/$variant/run" -I "$src/tcs-vm" "$src"/tcs-vm/vm_*.c "$out/$variant"/vm_library.c \
      "$out/$variant"/*.o -lm || exit 1
  fi
done

# On Windows, lines end in another way.
same() { diff --strip-trailing-cr "$@"; }
failed=0
fail() {
  echo "FAIL $*"
  failed=1
}
names=("$@")
[ $# -gt 0 ] || for file in "$here"/*.cs; do [[ $file == *.ref.cs ]] || names+=("$(basename "$file" .cs)"); done
for name in "${names[@]}"; do
  times=$(sed -n 's,^// Runs \([0-9]*\) times\.$,\1,p' "$here/$name.cs")
  # Runs that the program does not count are all the same.
  if [ -n "$times" ]; then alike=1; else times=3 alike=3; fi
  space=$(sed -n 's,^namespace \([A-Za-z]*\);.*,\1,p' "$here/$name.cs")
  dotnet "$out/dotnet/run.dll" "$space" "$times" >"$out/$name.expected" 2>"$out/$name.expected-stops"
  end=$?
  if [ -f "$here/$name.txt" ]; then
    for ((i = 0; i < alike; i++)); do cat "$here/$name.txt"; done | same - "$out/$name.expected" >"$out/$name.log" || {
      fail "$name: .NET says something else than $name.txt" && head -10 "$out/$name.log"
    }
  fi
  $tcs c "$out/$name.c" "${libraries[@]}" "$here/$name.cs" >"$out/$name.log" 2>&1 || {
    fail "$name: not compiled" && head -5 "$out/$name.log"
    continue
  }
  $tcs vm "$out/$name.tcsb" "${libraries[@]}" "$here/$name.cs" >"$out/$name.log" 2>&1 || {
    fail "$name: no module" && head -5 "$out/$name.log"
    continue
  }
  for variant in $variants; do
    program=$out/$variant/$name
    run=("$program.program")
    [ "$variant" != emcc ] || run=(node "$program.program")
    [[ $variant != vm* ]] || run=("$out/$variant/run" "$out/$name.tcsb")
    [[ $variant == vm* ]] || compile "$variant" -o "$program.program" "$out/$name.c" "$out/$variant"/*.o -lm $([ "$variant" != emcc ] || echo "$emcc_link") >"$out/$name.log" 2>&1 || {
      fail "$name: C of $variant" && head -20 "$out/$name.log"
      continue
    }
    within 300 "${run[@]}" "$times" >"$program.out" 2>"$program.stops"
    got=$?
    if [ $got != $end ]; then
      fail "$name ($variant): ends with $got instead of $end" && head -20 "$program.stops"
    elif ! same "$out/$name.expected" "$program.out" >"$out/$name.log" || ! same "$out/$name.expected-stops" "$program.stops" >"$out/$name.log"; then
      fail "$name ($variant): says something else" && head -10 "$out/$name.log"
    elif [[ $variant == *-check ]] && ! within 300 "${run[@]}" short >"$program.out" 2>"$program.stops"; then
      fail "$name ($variant): is broken when the memory ends" && head -20 "$program.stops"
    else
      echo "ok $name ($variant)"
    fi
  done
done
exit $failed
