#!/usr/bin/env bash
# Throwaway. vm.sh <vm|il|check> <out.tcsb, for vm> <game files>...: the tcs with the pass, on .NET, with the library
cd "$(dirname "$0")/../.."
what=$1; shift; args=("$what"); [[ $what == vm ]] && { args+=("$1"); shift; }
for f in src/tcs-system/*.cs src/tcs-system/tcs/*.cs cs-lib/*.cs cs-lib/lub/*.cs cs-lib/lubx/*.cs; do args+=(--lib "$f"); done
exec bash scripts/tcs.sh "${args[@]}" "$@"
