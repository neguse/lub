#!/usr/bin/env bash
# Removes what a run made except its proof: the game copy (with .lub/ and save/) and the runtime directory.
#   cleanup.sh <run>
# Processes are not touched here: drive.py and os-input.sh wait for or stop the lub and Xvfb they started.
set -euo pipefail
run="$(cd "${1:?usage: cleanup.sh <run>}" && pwd)"
case "$run" in */.verify/*) ;; *) echo "cleanup: $run is not a run under .verify/" >&2; exit 1 ;; esac
rm -rf "$run/game" "$run/xdg"
echo "kept: $run/proof"
ls "$run/proof"
