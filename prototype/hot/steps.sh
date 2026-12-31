#!/usr/bin/env bash
# Throwaway. steps.sh build | [FORMS="spirv wgsl"] steps.sh run <saves> <old> <new> <game file>
cd "$(dirname "$0")/../.."; out=prototype/hot/run/steps; mkdir -p $out; runtime=src/tcs-runtime
if [ "$1" = build ]; then
  args=(); for f in src/tcs-system/*.cs src/tcs-system/tcs/*.cs; do args+=(--lib "$f"); done
  for f in src/tcs/*/*.cs; do case $f in src/tcs/Cli/Host.ref.cs | src/tcs/Cli/Sources.cs) args+=("$f");; src/tcs/Cli/*) ;; */dotnet/*|*/obj/*) ;; *) args+=("$f");; esac; done
  bash scripts/tcs.sh c $out/steps.c "${args[@]}" tests/tcs/live/measure/Clock.ref.cs prototype/hot/steps/Steps.cs || exit 1
  gcc -std=gnu17 -O2 -g -ffp-contract=off -I $runtime -o $out/steps $out/steps.c tests/tcs/live/measure/host.c $runtime/*.c $runtime/{fmt,math,utf8}/*.c -lm; exit
fi
shift; libs=(); for f in src/tcs-system/*.cs src/tcs-system/tcs/*.cs cs-lib/*.cs cs-lib/lub/*.cs cs-lib/lubx/*.cs; do libs+=(--lib "$f"); done
gpu=(); for f in ${FORMS:-}; do gpu+=(--gpu "$f"); done
exec ${UNDER:-} $out/steps "${gpu[@]}" "$1" "$2" "$3" "${libs[@]}" "$4"
