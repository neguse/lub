#!/usr/bin/env bash
# tests/tcs/speed.sh <commit>: counts the instructions that tcs in C needs to compile a program for the first time and for the saves after that
# (live/measure.sh), and the VM for a reload (vm/measure.sh), in this tree and in that of the commit. Fails when one of them has grown by more than 3 %.
# valgrind counts, so what else runs on the machine makes no difference. Both work on the sources of the commit, or, where the language has changed
# so that the tcs of this tree does not take them, on those of this tree.
set -euo pipefail
cd "$(dirname "$0")/../.."
here=$PWD
commit=$(git rev-parse --verify "${1:?usage: tests/tcs/speed.sh <commit>}^{commit}")
out=$(mktemp -d)
trap 'git worktree remove --force "$out/tree"; rm -rf "$out"' EXIT
git worktree add --quiet --detach "$out/tree" "$commit"
if [[ ! -e $out/tree/tests/tcs/live/measure.sh || ! -e $out/tree/tests/tcs/vm/measure.sh ]]; then
  echo "$commit has nothing to compare with"
  exit 0
fi

take() { # <tree with the sources>
  work=$1
  files=()
  for file in "$work"/src/tcs-system/*.cs "$work"/src/tcs-system/tcs/*.cs; do files+=(--lib "$file"); done
  while IFS= read -r file; do files+=("$file"); done \
    < <(find "$work/src/tcs" -mindepth 2 -maxdepth 2 -name '*.cs' -not -path '*/dotnet/*' | LC_ALL=C sort)
}
ours=$(scripts/build-tcs-dotnet.sh)
theirs=$(cd "$out/tree" && scripts/build-tcs-dotnet.sh)
take "$out/tree"
# shellcheck disable=SC2086 # two words: dotnet and the program
if ! $ours check "${files[@]}" >/dev/null 2>&1; then
  echo "the tcs of this tree does not take the sources of $commit: both work on those of this tree"
  take "$here"
  if ! $theirs check "${files[@]}" >/dev/null 2>&1; then
    echo "and that of $commit does not take these: there is nothing to compare"
    exit 0
  fi
fi

count() { # <name> <program and its arguments>
  valgrind --tool=cachegrind --cache-sim=no --cachegrind-out-file=/dev/null --log-file="$out/$1.log" "${@:2}" >/dev/null || return
  sed -n 's/^.*I *refs: *//p' "$out/$1.log" | tr -d ,
}

declare -A counts
for tree in "$out/tree" "$here"; do
  name=$([[ $tree == "$here" ]] && echo now || echo before)
  (cd "$tree" && OUT="$out/$name/save" tests/tcs/live/measure.sh 1 && OUT="$out/$name/reload" tests/tcs/vm/measure.sh 1) >"$out/$name.log"
  dotnet "$out/$name/reload/steps/tcs-vm-tests.dll" measure "$work" "$out/$name/reload/edits"
  # With the least that can be edited, a line of comment. What it needs is no part of the saves.
  counts[$name-first]=$(count "$name-first" "$out/$name/save/measure" 1 "a line above everything" "${files[@]}")
  whole=$(count "$name-save" "$out/$name/save/measure" 2 "" "${files[@]}")
  counts[$name-save]=$((whole - counts[$name-first]))
  counts[$name-reload]=$(count "$name-reload" "$out/$name/reload/measure" 5 "$out/$name"/reload/edits/{method,static,type}.steps)
done

grown=0
for what in first save reload; do
  before=${counts[before-$what]} now=${counts[now-$what]}
  awk -v what="$what" -v before="$before" -v now="$now" \
    'BEGIN { by = (now / before - 1) * 100; printf "%-7s %14d -> %14d instructions, %+.2f %%\n", what, before, now, by; exit by > 3 }' || grown=1
done
exit $grown
