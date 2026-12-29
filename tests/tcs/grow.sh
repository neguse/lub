#!/usr/bin/env bash
# tests/tcs/grow.sh [part of a name]: whether a program of twice the size costs tcs twice the work, once with a module for the VM and once with C at its
# end, and the VM that takes the module, for each way in which a program gets big.
# What takes the square of it is too slow just where a game has much data. All of it has to do with a small stack, whatever the size: lub compiles in its
# main thread, and Windows gives that one 1 MB.
# Then the largest object and the largest statics that tcs lets through, for which the VM has to have room.
#
# Counts the blocks of C that run, so what else runs on the machine makes no difference. The smallest program is so big that the VM leaves out what
# it does for small functions only. CC says how the C is built. LUB_TCS is the .NET tcs to use
# (scripts/build-tcs-dotnet.sh). What is built and written stays in build-tcs-grow/, or in OUT.
set -euo pipefail
cd "$(dirname "$0")/../.."
only=${1:-}
out=${OUT:-build-tcs-grow}
mkdir -p "$out"
tcs=${LUB_TCS:-$(scripts/build-tcs-dotnet.sh)}
runtime=src/tcs-runtime
library=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs; do library+=(--lib "$file"); done
sources=()
for file in $(find src/tcs -mindepth 2 -maxdepth 2 -name '*.cs' -not -path '*/dotnet/*' | LC_ALL=C sort); do sources+=("$file"); done

cat >"$out/count.c" <<'EOF'
#include <stdio.h>
static unsigned long long blocks;
void __sanitizer_cov_trace_pc(void) { blocks++; }
__attribute__((destructor)) static void say(void) { fprintf(stderr, "blocks %llu\n", blocks); }
EOF
compile="${CC:-gcc} -std=gnu17 -O1 -w -fno-strict-aliasing -ffp-contract=off -I $runtime -I src/tcs-vm"
c=(tests/tcs/self/host.c "$runtime"/*.c "$runtime"/{fmt,math,utf8}/*.c)
$compile -c -o "$out/count.o" "$out/count.c"
$tcs c "$out/tcs.c" "${library[@]}" "${sources[@]}"
cmake -DSYSTEM=src/tcs-system -DOUT="$out/vm_library.c" -P src/tcs-vm/library.cmake
$compile -fsanitize-coverage=trace-pc -o "$out/tcs" "$out/tcs.c" "${c[@]}" "$out/count.o" -lm &
$compile -fsanitize-coverage=trace-pc -DHOST_VM -o "$out/vm" src/tcs-vm/vm_*.c "$out/vm_library.c" "${c[@]}" "$out/count.o" -lm
wait $!

blocks() { # <what to run>...: how many blocks it needs
  if ! (ulimit -s 256 && exec "$@") 2>"$out/said" >"$out/printed"; then
    cat "$out/said" "$out/printed" >&2
    return 1
  fi
  sed -n 's/^blocks //p' "$out/said"
}

failed=0
# <name> <the text before> <what stands there many times, with & for its number and @ for the next one> <the text behind, with @ for the one that would be
# next> <what the program prints>
# TOP is what stands as many times above all that.
shape() {
  local name=$1 before=$2 each=$3 after=$4 prints=$5 size counts=()
  [[ $name == *"$only"* ]] || return 0
  for size in 1000 2000 4000; do
    {
      [ -z "${TOP:-}" ] || seq 1 "$size" | sed "s/.*/$TOP/"
      printf '%s\n' "$before"
      paste -d ' ' <(seq 1 "$size") <(seq 2 $((size + 1))) | sed -E "s/(.*) (.*)/$(sed 's/&/\\1/g; s/@/\\2/g' <<<"$each")/"
      printf '%s\nstatic class Program { static void Main() { Console.WriteLine($"{%s}"); } }\n' "${after//@/$((size + 1))}" "$prints"
    } >"$out/$name.cs"
    counts+=("$(blocks "$out/tcs" vm "$out/$name.tcsb" "${library[@]}" "$out/$name.cs")" "$(blocks "$out/vm" "$out/$name.tcsb")")
    counts+=("$(blocks "$out/tcs" c "$out/$name.c" "${library[@]}" "$out/$name.cs")")
  done
  # From 2000 to 4000 it is twice what it is from 1000 to 2000; the square would make it four times.
  # Less than 20 million blocks take some milliseconds: so it is with the walks of the VM over a function, which have a limit (MOST_BITS)
  awk -v name="$name" -v counts="${counts[*]}" 'BEGIN {
    split(counts, n, " ")
    split("tcs vm|the VM|tcs c", what, "|")
    for (i = 1; i <= 3; i++) {
      first = n[3 + i] - n[i]; second = n[6 + i] - n[3 + i]; by = second / (first > 0 ? first : 1)
      bad = by > 2.6 && second > 20000000
      printf "%-18s %-6s %11d blocks for the last 2000, %4.2f times as many as for the 1000 before%s\n", name, what[i], second, by, bad ? "  <-- too many" : ""
      any = any || bad
    }
    exit any }' || failed=1
}

data='static class Data { public static'
shape ints "$data readonly List<int> Table = [" '&,' '0]; }' 'Data.Table.Count'
shape strings "$data readonly List<string> Table = [" '"name &",' '""]; }' 'Data.Table.Count'
shape records "record struct Part(int Id, string Name, float X); $data readonly List<Part> Table = [" 'new Part(&, "part", 0.5f),' 'new Part(0, "", 1)]; }' 'Data.Table.Count'
shape objects "class Part { public required int Id; public string Name = \"\"; } $data readonly List<Part> Table = [" 'new Part { Id = & },' 'new Part { Id = 0 }]; }' 'Data.Table.Count'
shape lists "$data readonly List<List<int>> Table = [" '[&, 1, 2, 3],' '[]]; }' 'Data.Table.Count'
shape pairs "$data readonly Dictionary<string, int> Table = [" '("key &", &),' '("", 0)]; }' 'Data.Table.Count'
shape choices "$data List<int> Of(bool isHard) => [" 'isHard ? & : 1,' '0]; }' 'Data.Of(true).Count'
shape numbers-switch "$data int Of(int x) => x switch {" '& => & % 7,' '_ => 0 }; }' 'Data.Of(3)'
shape strings-switch "$data int Of(string x) => x switch {" '"key &" => & % 7,' '_ => 0 }; }' 'Data.Of("key 3")'
shape statements "$data int Run() { var x = 0;" 'if (x > &) x -= 2; else x += &;' 'return x; } }' 'Data.Run()'
shape locals "$data int Run(int x) { var v0 = x;" 'var v& = v0 + &;' 'return v0; } }' 'Data.Run(1)'
shape calls "$data int Add(int a, int b) => a + b; public static int Run() { var x = 0;" 'x = Add(x % 7, Add(x, &));' 'return x; } }' 'Data.Run()'
shape loops "$data int Run(List<int> xs) { var s = 0;" 'foreach (var x in xs) s += x;' 'return s; } }' 'Data.Run([1, 2])'
shape one-loop "$data int Run(List<int> xs) { var s = 0; foreach (var x in xs) {" 'if (x > &) s += &;' '} return s; } }' 'Data.Run([1, 2])'
shape lambdas "$data int Run(List<int> xs) { var s = 0;" 's += xs.Count(x => x > &);' 'return s; } }' 'Data.Run([1, 2])'
shape functions "static class Data {" 'public static int F&(int x) => x + &;' '}' 'Data.F3(1)'
shape constants "static class Data {" 'public const int C& = & % 7;' '}' 'Data.C3'
shape statics "static class Data {" 'public static readonly List<int> L& = [&];' '}' 'Data.L3.Count'
shape fields "class Big {" 'public int F& = &;' '}' 'new Big { }.F3'
shape names "enum Kind {" 'K&,' 'Last }' 'Kind.K3'
shape classes "" 'class C& { public int X = &; public int Of() => X + 1; }' "" 'new C3 { }.Of()'
shape chain "" 'class C& { public C@? Next = null; public int X = &; }' 'class C@ { }' 'new C1 { }.X'
shape static-chain "record struct V(int X);" 'static class S& { public static readonly V A = new V(S@.A.X + 1); }' 'static class S@ { public static readonly V A = new V(1); }' 'S1.A.X'
shape circle "" 'union U&(U@, int);' 'union U@(U1, int); static class Data { public static bool Is(U1 x) => x is int; }' 'Data.Is(3)'
shape implementers "interface IThing { int Of(); } $data int Run(IThing x) => x.Of(); }" 'class C& : IThing { public int Of() => &; }' "" 'Data.Run(new C3 { })'
TOP='record struct C&(Tree? Next, int X);' shape cases "$data int Of(Tree tree) => tree is C3 x ? x.X : 0; } union Tree(" 'C&,' 'int);' 'Data.Of(new C3(null, 3))'
TOP='record struct C&(Tree? Next, int X);' shape keys "$data bool Has(List<Tree> all, Tree one) => all.Contains(one); } union Tree(" 'C&,' 'int);' 'Data.Has([new C3(null, 3)], new C3(null, 3))'

# 512 fields, and as many statics, of 4096 values each (Bulk.cs), nearly all of 8 bytes.
if [[ largest == *"$only"* ]]; then
  {
    echo "record struct Most($(seq 1 4094 | sed 's/.*/long P&/' | paste -s -d ','));"
    echo "class Room { $(seq 1 512 | sed 's/.*/public Most? F& = null;/') }"
    echo "static class Data { $(seq 1 512 | sed 's/.*/public static Most? F& = null;/') }"
    echo 'static class Program { static void Main() { Console.WriteLine($"{new Room { }.F512 == null} {Data.F512 == null}"); } }'
  } >"$out/largest.cs"
  { blocks "$out/tcs" vm "$out/largest.tcsb" "${library[@]}" "$out/largest.cs" && blocks "$out/vm" "$out/largest.tcsb"; } >/dev/null || failed=1
fi
exit $failed
