#!/usr/bin/env bash
# Throwaway. The first version of the layer, which stood outside of tcs, on top of v0.2.0-rc.9. Two numbers come from it that the layer inside of tcs can not give.
#   measure.sh build            builds it
#   measure.sh picture          the same draws on the CPU (Gpu.Draw as it is written) and on the GPU, pixel by pixel
#   measure.sh gpu <rounds>     GPU time of the pass: Slang, C# only, and C# only with the normalize of the GPU
# env RC9: a checkout of v0.2.0-rc.9 in which scripts/build-release.sh has run.
cd "$(dirname "$0")" || exit 1; : "${RC9:?a checkout of v0.2.0-rc.9 in which scripts/build-release.sh has run}"; export RC9; lub=${LUB:-$RC9/build-release-linux/lub}; mkdir -p run/home; H=$PWD/run/home
split() { local out=$1 a=() f; shift; while [ "$1" != -- ]; do a+=("$1"); shift; done; shift
  for f in "$RC9"/src/tcs-system/*.cs "$RC9"/src/tcs-system/tcs/*.cs "$RC9"/cs-lib/*.cs "$RC9"/cs-lib/lub/*.cs "$RC9"/cs-lib/lubx/*.cs lib/*.cs; do a+=(--lib "$f"); done; dotnet split/bin/Release/net11.0/tcs-tests.dll "$out" "${a[@]}" "$@" | tail -1; }
run() { local game=$1 commands=$2; shift 2; printf '%s\n' "$commands" '{"cmd":"quit"}' | env "$@" HOME="$H" XDG_DATA_HOME="$H" XDG_CACHE_HOME="$H" timeout 90 "$lub" "$game" --virtual --backend vulkan 2>&1; }
middle() { awk '{v[$1]=v[$1] " " $2} END { for (g in v) { n=split(v[g],x," "); asort(x); printf "%-10s %.4f ms (%.4f to %.4f, %d rounds)\n", g, x[int((n+1)/2)], x[1], x[n], n } }' | sort; }
case $1 in
build) dotnet build split -c Release -v q -nologo 2>&1 | grep -E 'error' | sort -u; ls split/bin/Release/net11.0/tcs-tests.dll ;;
picture)
  split run/slow.tcsb --slow -- slow/Harbor.cs; split run/one.tcsb -- ../hot/melted/Harbor.cs
  for g in slow one; do s=$(date +%s%N); run run/$g.tcsb '{"cmd":"run","frames":1,"capture":"'$PWD'/run/'$g'.png"}' A=1 | grep -i error; echo "$g: $((($(date +%s%N) - s) / 1000000)) ms from the start of lub to its end"; done
  python3 diff.py run/slow.png run/one.png ;;
gpu)
  d=run/gpu; mkdir -p $d/today $d/melted; cp -r ../hot/today/* ../hot/Probe.cs $d/today; for g in today melted; do sed -E 's/time \+= dt;/time += dt;\n        Probe.Tick();/' ../hot/$g/Harbor.cs > $d/$g/Harbor.cs; done
  split $d/melted.tcsb -- $d/melted/Harbor.cs ../hot/Probe.cs; split $d/normalize.tcsb --native-normalize -- $d/melted/Harbor.cs ../hot/Probe.cs
  for i in $(seq "${2:-3}"); do for g in today/Harbor.csproj melted.tcsb normalize.tcsb; do echo "${g%%[./]*} $(run $d/$g '{"cmd":"run","frames":1200}' A=1 | grep -oE 'median [0-9.]+' | cut -d' ' -f2)"; done; done | middle ;;
esac
