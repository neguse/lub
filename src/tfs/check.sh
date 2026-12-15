#!/usr/bin/env bash
# Checks tfs against the F# compiler and against itself.
#   1. Builds tfs with the .NET F# compiler and has it convert its own source to TinyC#.
#   2. Builds that TinyC# as a C program with tcs, and checks that this tfs writes the same TinyC# for the tfs source.
#   3. Converts the sample (tests/tfs/flappy) with it, runs the result as C, and compares the output with the same F# run on .NET.
# Requires the dotnet SDK and a C compiler.
#
# Usage: src/tfs/check.sh [work-dir]   (default: a temporary directory, removed at the end)
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$repo_root"
if [[ $# -ge 1 ]]; then
  work="$1"
  mkdir -p "$work"
else
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
fi
export LUB_TCS="${LUB_TCS:-$(scripts/build-tcs-dotnet.sh)}"

tcs=src/tcs
host_refs=(--ref "$tcs/Api/TcsFiles.cs" --ref "$tcs/Cli/CliProcess.cs")
# tfs reads C# declarations with the tcs compiler, so the compiler is a reference when tfs is converted and a source when it is built
compiler=("$tcs"/Compiler/*.cs)
compiler_refs=()
for f in "${compiler[@]}"; do compiler_refs+=(--ref "$f"); done
api=("$tcs"/Api/TcsResult.cs "$tcs"/Api/TcsInputs.cs "$tcs"/Api/TcsCompile.cs)
own=(src/tfs/Ast.fs src/tfs/Lex.fs src/tfs/Parse.fs src/tfs/Typ.fs src/tfs/Api.fs src/tfs/Infer.fs src/tfs/Emit.fs src/tfs/Tool.fs)
prelude=src/tfs/prelude/FsPrelude.cs
mapfile -t cflags < <("$tcs"/cflags.sh)

dotnet build src/tfs/tfs.fsproj -c Release -v q --nologo -o "$work/stage0" > "$work/stage0.log" || { cat "$work/stage0.log"; exit 1; }
dotnet "$work/stage0/tfs.dll" "${compiler_refs[@]}" "${host_refs[@]}" -o "$work/tfs.stage0.cs" "${own[@]}"

mkdir -p "$work/native"
"$tcs"/ship.sh "$work/native" > /dev/null
scripts/tcs.sh c --lib "${host_refs[@]}" "${compiler[@]}" "${api[@]}" "$work/tfs.stage0.cs" "$prelude" -o "$work/native/tfs.c"
"${CC:-cc}" "${cflags[@]}" -w -I "$work/native" -DTCS_MAIN_SOURCE='"tfs.c"' \
  -DTCS_MAIN_ARG=tcs_entry_Tool_Arg -DTCS_MAIN_STEP=tcs_entry_Tool_Step "$tcs/Native/main.c" -o "$work/native/tfs" -lm
"$work/native/tfs" "${compiler_refs[@]}" "${host_refs[@]}" -o "$work/tfs.stage1.cs" "${own[@]}"
cmp "$work/tfs.stage0.cs" "$work/tfs.stage1.cs"
echo "tfs: the tfs built by F# and the tfs built by tfs write the same TinyC# for tfs ($(wc -l < "$work/tfs.stage1.cs" | tr -d " ") lines)"

sample=tests/tfs/flappy
"$work/native/tfs" -o "$work/sim.cs" "$sample/Logic.fs" "$sample/Sim.fs"
scripts/tcs.sh c --entry Program -o "$work/sim.c" "$work/sim.cs" "$prelude"
"${CC:-cc}" "${cflags[@]}" -w "$work/sim.c" -o "$work/sim" -lm
"$work/sim" > "$work/sim.tfs.txt"
dotnet build "$sample/Sim.fsproj" -c Release -v q --nologo -o "$work/sim-dotnet" > "$work/sim-dotnet.log" || { cat "$work/sim-dotnet.log"; exit 1; }
dotnet "$work/sim-dotnet/Sim.dll" > "$work/sim.fsharp.txt"
cmp "$work/sim.tfs.txt" "$work/sim.fsharp.txt"
echo "tfs: the sample prints the same $(wc -l < "$work/sim.fsharp.txt" | tr -d " ") lines converted by tfs as built by F#"
