#!/bin/bash
# tests/tcs/cl.sh <words for gcc>: cl of MSVC for the scripts here, which speak to gcc. It knows the words that they use, and stops at any other.
set -euo pipefail
words=() files=() objects=() out= only=
place() { cygpath -m "$1"; }
while [ $# -gt 0 ]; do
  case $1 in
  -c) only=1 ;;
  -o) out=$(place "$2") && shift ;;
  -I) words+=("-I$(place "$2")") && shift ;;
  -I*) words+=("-I$(place "${1#-I}")") ;;
  -D*) words+=("$1") ;;
  -std=c17 | -std=gnu17) words+=(-std:c17) ;;
  -Wall) words+=(-W3) ;;
  -Werror) words+=(-WX) ;;
  -w) words+=(-w) ;;
  -O2) words+=(-O2) ;;
  # What cl does by itself, or does not have.
  -Wextra | -ffp-contract=off | -fno-strict-aliasing | -lm) ;;
  *.c) files+=("$(place "$1")") ;;
  *.o) objects+=("$(place "$1")") ;;
  *) echo "cl.sh: no such word: $1" >&2 && exit 2 ;;
  esac
  shift
done
common=(-nologo -utf-8 -MP4 -D_CRT_SECURE_NO_WARNINGS "${words[@]}")
if [ -n "$only" ]; then
  exec cl "${common[@]}" -c "-Fo:$out" "${files[@]}"
fi
mkdir -p "$out.objects"
exec cl "${common[@]}" "-Fe:$out" "-Fo:$out.objects/" "${files[@]}" -link "${objects[@]}"
