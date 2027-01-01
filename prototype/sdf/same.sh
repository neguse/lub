#!/bin/bash
# Throwaway. same.sh: for every word, the function of a place against the tree of today. First the distance and the color at 150 places, then the tree that the function writes down.
# record ends with "3 differ": those are the three cases that have to.
cd "$(dirname "$0")"; mkdir -p out; root=../..
gcc -O2 -w -I$root/src -I$root/include -Isame same/same.c -lm -o out/same || exit 1
python3 logs.py same 1 | out/same | tail -${1:-1}
python3 logs.py record 1 | tail -4
