#!/usr/bin/env python3
"""Drive lub --control through a script, one command at a time, and record everything in <run>/proof.

  drive.py <run> <script> [--name NAME] [--lub PATH] [--entry ARG] [--env K=V]... [-- <more lub args>]

The script has one item per line:
  {"cmd":...}     sent to lub; the driver waits for its answer (events before it are recorded too)
  $ <shell>       run in <run>/game between commands (edit a file before {"cmd":"wait","for":"reload"})
  # ...           a comment; blank lines are skipped
Capture paths are relative to <run>/game, so write them as ../proof/<name>.png.

lub runs headless with no display (DISPLAY and WAYLAND_* unset, XDG_RUNTIME_DIR=<run>/xdg),
so nothing reaches the desktop of the machine.
Writes <run>/proof/<name>.transcript (> sent, < received, $ shell, = its exit code) and <name>.stderr.
Exits 0 only when every command answered ok and lub exited 0.
"""
import argparse
import os
import pathlib
import queue
import shlex
import subprocess
import sys
import threading
import json
import time

REPO = pathlib.Path(__file__).resolve().parents[4]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("run")
    ap.add_argument("script")
    ap.add_argument("--name", help="name of the proof files (default: the script's name)")
    ap.add_argument("--lub", default=str(REPO / "build-release-linux" / "lub"))
    ap.add_argument("--entry", help="the entry lub gets (default: the only .csproj in <run>/game)")
    ap.add_argument("--backend", default=os.environ.get("LUB_VERIFY_BACKEND", "sdlgpu:lavapipe"))
    ap.add_argument("--env", action="append", default=[], help="K=V given to lub")
    ap.add_argument("--timeout", type=float, default=600,
                    help="seconds one command may take until its answer, events included; also the limit for lub to end at the close")
    ap.add_argument("rest", nargs="*", help="more lub arguments, after --")
    a = ap.parse_args()

    run = pathlib.Path(a.run).resolve()
    game = run / "game"
    proof = run / "proof"
    name = a.name or pathlib.Path(a.script).stem
    entry = a.entry
    if entry is None:
        projects = sorted(game.glob("*.csproj"))
        if len(projects) != 1:
            sys.exit(f"drive.py: {game} has {len(projects)} .csproj files; give --entry")
        entry = projects[0].name

    env = {k: v for k, v in os.environ.items() if k not in ("DISPLAY", "WAYLAND_DISPLAY", "WAYLAND_SOCKET")}
    env["XDG_RUNTIME_DIR"] = str(run / "xdg")
    # Always this checkout's tcs and cs-lib: an exported LUB_TCS from another checkout would test another compiler
    env["LUB_TCS"] = "dotnet " + str(REPO / "build-tcs" / "tcs.dll")
    env["LUB_CS_LIB"] = str(REPO / "cs-lib")
    for kv in a.env:
        k, _, v = kv.partition("=")
        env[k] = v

    argv = [a.lub, entry, "--backend", a.backend, "--headless", "--control", *a.rest]
    out = open(proof / f"{name}.transcript", "w", encoding="utf-8")
    err = open(proof / f"{name}.stderr", "w", encoding="utf-8")
    out.write("# " + shlex.join(argv) + "\n")
    out.write("# LUB_TCS=" + env["LUB_TCS"] + "\n")
    # restore_signals=False keeps SIGPIPE ignored in lub, so a closed pipe ends it with exit 1, not a signal
    lub = subprocess.Popen(argv, cwd=game, env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=err,
                           text=True, encoding="utf-8", restore_signals=False)
    lines = queue.Queue()

    def pump():
        for line in lub.stdout:
            lines.put(line.rstrip("\n"))
        lines.put(None)

    threading.Thread(target=pump, daemon=True).start()

    failed = 0
    ended = False
    closed = False
    for raw in pathlib.Path(a.script).read_text(encoding="utf-8").splitlines():
        item = raw.strip()
        if not item or item.startswith("#"):
            continue
        if item.startswith("$"):
            sh = item[1:].strip()
            r = subprocess.run(sh, shell=True, cwd=game, env=env, capture_output=True, text=True)
            out.write(f"$ {sh}\n")
            for l in (r.stdout + r.stderr).splitlines():
                out.write(f"  {l}\n")
            out.write(f"= {r.returncode}\n")
            failed += r.returncode != 0
            continue
        if ended:
            out.write(f"! not sent, lub has ended: {item}\n")
            failed += 1
            continue
        out.write(f"> {item}\n")
        out.flush()
        try:
            lub.stdin.write(item + "\n")
            lub.stdin.flush()
        except BrokenPipeError:
            # lub ended before this line; its stdout still ends, and the loop below records that
            pass
        # A deadline per command: a game that logs every frame must not keep a long run alive
        deadline = time.monotonic() + a.timeout
        while True:
            try:
                line = lines.get(timeout=max(0.0, deadline - time.monotonic()))
            except queue.Empty:
                out.write(f"! no answer in {a.timeout} s\n")
                failed += 1
                ended = True
                lub.kill()
                break
            if line is None:
                out.write("! lub closed stdout\n")
                failed += 1
                ended = closed = True
                break
            out.write(f"< {line}\n")
            out.flush()
            msg = json.loads(line)
            if "event" in msg:
                continue
            failed += msg.get("ok") is not True
            break

    try:
        lub.stdin.close()
    except OSError:
        pass
    # What lub writes after the last answer (OnQuit at the end of stdin) still goes to the transcript.
    # A game stuck in OnQuit never closes stdout and does not end on SIGTERM (SDL turns it into a quit event), so kill it
    deadline = time.monotonic() + a.timeout
    while not closed:
        try:
            line = lines.get(timeout=max(0.0, deadline - time.monotonic()))
        except queue.Empty:
            out.write(f"! lub did not end in {a.timeout} s after its stdin closed; killed\n")
            failed += 1
            lub.kill()
            break
        if line is None:
            break
        out.write(f"< {line}\n")
    code = lub.wait()
    out.write(f"# exit {code}\n")
    out.close()
    err.close()
    print(f"{proof / (name + '.transcript')}: {failed} failed, lub exit {code}")
    sys.exit(0 if failed == 0 and code == 0 else 1)


if __name__ == "__main__":
    main()
