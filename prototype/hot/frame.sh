#!/bin/bash
# Throwaway. frame.sh <rounds> [boats]: GPU time of the pass and CPU time of the drawing part of a frame in the harbor, in Slang (today) and in C# only (melted),
# the ways taking turns. The GPU and the CPU are measured in runs of their own, because the probe for the GPU costs CPU time.
cd "$(dirname "$0")"; mkdir -p home run; n=${2:-12}; every=$((n == 12 ? 3 : n / 4 + 1)); w=$(python3 -c "import math; print(max(4, math.ceil(math.sqrt($n))))"); lub=${LUB:-../../build-release-linux/lub}
for g in today melted; do
  for what in gpu cpu; do d=run/frame-$n/$what/$g; rm -rf "$d"; mkdir -p "$d"; cp -r $g/* "$d"; done
  sed -E "s/i < 12; i\+\+/i < $n; i++/; s/i % 3 != 0/i % $every != 0/; s#new Vec2\(i % 4 \* 4 - 6, i / 4 \* 4 - 3\)#new Vec2((i % $w) * (16f / $w) - 6, i / $w * (12f / $w) - 3)#" $g/Harbor.cs > run/frame-$n/Harbor.cs
  sed -E 's/time \+= dt;/time += dt;\n        Probe.Tick();/' run/frame-$n/Harbor.cs > run/frame-$n/gpu/$g/Harbor.cs; cp Probe.cs run/frame-$n/gpu/$g/
  sed -E 's/^( *)(foreach \(var boat in boats\) boat\.Update\(dt, time\);)/\1\2\n\1Profiler.BeginScope("drawing");/; s/^( *)Gfx\.EndPass\(\);/\1Gfx.EndPass();\n\1Profiler.EndScope("drawing");/' run/frame-$n/Harbor.cs > run/frame-$n/cpu/$g/Harbor.cs
done
run() { printf '%s\n' '{"cmd":"run","frames":'$3'}' '{"cmd":"quit"}' | env HOME=$PWD/home XDG_DATA_HOME=$PWD/home XDG_CACHE_HOME=$PWD/home timeout 60 $lub run/frame-$n/$1/$2/Harbor.csproj --virtual --backend vulkan $4 2>&1; }
# --profile 100 logs the scopes after every 100 frames; the first of these has the start of the game in it and is left out.
cpu() { awk '/LUB_PROFILE_SCOPE label=every .*name=drawing / { n++; if (n > 1 && match($0, /avg_ms=[0-9.]+/)) v[++m] = substr($0, RSTART + 7, RLENGTH - 7) } END { asort(v); print m ? v[int((m + 1) / 2)] : "-" }'; }
one() { echo "gpu $(run gpu $1 1210 "" | grep -oE 'median [0-9.]+' | cut -d' ' -f2) cpu $(run cpu $1 610 "--profile 100" | cpu) ."; }
for i in $(seq $1); do
  for g in today melted; do echo "$g $(one $g)"; done
done | awk '{k=$1; for(i=2;i<NF;i++){ if($i=="gpu"||$i=="cpu"){ v[k" "$i]=v[k" "$i]" "$(i+1) } } } END { for (g in v) { n=split(v[g],x," "); asort(x); printf "%-18s %.4f ms (%.4f to %.4f, %d rounds)\n", g, x[int((n+1)/2)], x[1], x[n], n } }' | sort
