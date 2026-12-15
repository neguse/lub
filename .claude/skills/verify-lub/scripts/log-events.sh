#!/usr/bin/env bash
# Makes the game copy of a run print every input event it gets (mouse motion aside) and quit on Escape,
# so input sent from outside leaves lines to check: "ev <kind> key=<scancode> typed=<code point> button=<n> x= y= dy=".
#   log-events.sh <run> [<file>]   (default file: the one .cs in <run>/game with "public static void OnInit()")
# Kinds are Lub.EventKind: 2 KeyDown, 3 KeyUp, 4 MouseButtonDown, 5 MouseButtonUp, 7 MouseWheel, 9 Other.
set -euo pipefail
run="$(cd "${1:?usage: log-events.sh <run> [<file>]}" && pwd)"
file="${2:-$(grep -l 'public static void OnInit()' "$run"/game/*.cs | head -1)}"
grep -q 'public static void OnEvent' "$file" && { echo "log-events: $file already has OnEvent" >&2; exit 1; }
python3 - "$file" <<'EOF'
import sys
p = sys.argv[1]
s = open(p, encoding="utf-8").read()
probe = """public static void OnEvent(EventData e)
    {
        if (e.Kind == EventKind.MouseMotion) return;
        Console.WriteLine("ev " + (int)e.Kind + " key=" + e.Key + " typed=" + e.Typed + " button=" + e.Button + " x=" + e.X + " y=" + e.Y + " dy=" + e.Dy);
        if (e.Kind == EventKind.KeyDown && e.Key == 41) App.Quit(0);
    }

    public static void OnInit()"""
s = s.replace("public static void OnInit()", probe, 1)
open(p, "w", encoding="utf-8").write(s)
EOF
echo "log-events: $file"
