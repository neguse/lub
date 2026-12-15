#!/usr/bin/env bash
# Removes what a run made except its proof: the game copy (with .lub/) and the runtime directory (with the game's save/).
#   cleanup.sh <run>
# Processes are not touched here: drive.py and os-input.sh wait for or stop the lub and Xvfb they started.
set -euo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd -P)"
run="$(cd "${1:?usage: cleanup.sh <run>}" && pwd -P)"
# Only a directory directly under this checkout's .verify/ (symlinks resolved), never anything else
rel="${run#"$repo"/.verify/}"
case "$rel" in "$run"|''|*/*) echo "cleanup: $run is not a run under $repo/.verify/" >&2; exit 1 ;; esac
rm -rf "$run/game" "$run/xdg"
echo "kept: $run/proof"
ls "$run/proof"
