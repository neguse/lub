#!/usr/bin/env python3
"""Drive lub --control through a script, one command at a time, and record everything in <run>/proof.

  drive.py <run> <script> [--name NAME] [--lub PATH] [--entry ARG] [--env K=V]... [-- <more lub args>]

The script has one item per line:
  {"cmd":...}     sent to lub; the driver waits for its answer (events before it are recorded too)
  $ <shell>       run in <run>/game between commands (edit a file before {"cmd":"wait","for":"reload"})
  # ...           a comment; blank lines are skipped
Capture paths are relative to <run>/game, so write them as ../proof/<name>.png.

lub runs headless with no display and no session bus (DISPLAY, WAYLAND_* and DBUS_SESSION_BUS_ADDRESS unset,
XDG_RUNTIME_DIR=<run>/xdg; TMPDIR, XDG_CACHE_HOME and XDG_DATA_HOME in it too); headless, it opens no gamepad or
sound device, so nothing reaches the desktop of the machine.
Writes <run>/proof/<name>.transcript (> sent, < received, $ shell, = its exit code) and <name>.stderr.
Exits 0 only when every command answered ok and lub exited 0.
Linux only: lub dies with this driver (PR_SET_PDEATHSIG), and what a $ line detaches comes back to it (subreaper).
"""
import argparse
import ctypes
import os
import pathlib
import queue
import shlex
import signal
import tempfile
import subprocess
import sys
import threading
import json
import time
import traceback

REPO = pathlib.Path(__file__).resolve().parents[4]
PR_SET_PDEATHSIG = 1
PR_SET_CHILD_SUBREAPER = 36
# Every signal a person or a tool sends to stop a process, short of SIGKILL
STOP_SIGNALS = {signal.SIGINT, signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT, signal.SIGUSR1, signal.SIGUSR2, signal.SIGALRM}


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

    env = {k: v for k, v in os.environ.items() if k not in ("DISPLAY", "WAYLAND_DISPLAY", "WAYLAND_SOCKET", "DBUS_SESSION_BUS_ADDRESS")}
    env["XDG_RUNTIME_DIR"] = str(run / "xdg")
    # What the run writes besides its proof stays in the run: tcs's .NET debug pipes (TMPDIR) and the Vulkan
    # validation and mesa shader caches (XDG_CACHE_HOME), which would otherwise go to /tmp and ~/.cache
    env["TMPDIR"] = str(run / "xdg" / "tmp")
    env["XDG_CACHE_HOME"] = str(run / "xdg" / "cache")
    # A game's save/<name>/ is SDL_GetPrefPath, $XDG_DATA_HOME/<name>/ (else ~/.local/share/<name>/): in the run, a game
    # neither reads nor overwrites the user's own saves
    env["XDG_DATA_HOME"] = str(run / "xdg" / "data")
    # tcs's .NET would otherwise load its LTTng tracer where installed, which talks to the lttng session daemon
    env["DOTNET_LTTng"] = "0"
    # Always this checkout's tcs and cs-lib: an exported LUB_TCS from another checkout would test another compiler
    env["LUB_TCS"] = "dotnet " + str(REPO / "build-tcs" / "tcs.dll")
    env["LUB_CS_LIB"] = str(REPO / "cs-lib")
    for kv in a.env:
        k, _, v = kv.partition("=")
        env[k] = v

    # A stop signal ends the run through the one end below, at most once. Until the run is armed (and from the start
    # of its end) a signal only records the request, so none can land outside that end or cut it short
    requested = False
    armed = False

    def interrupted(*_):
        nonlocal requested
        if requested:
            return
        requested = True
        if armed:
            raise KeyboardInterrupt
    for sig in STOP_SIGNALS:
        signal.signal(sig, interrupted)

    argv = [a.lub, entry, "--backend", a.backend, "--headless", "--control", *a.rest]
    out = open(proof / f"{name}.transcript", "w", encoding="utf-8")
    err = open(proof / f"{name}.stderr", "w", encoding="utf-8")
    out.write("# " + shlex.join(argv) + "\n")
    out.write("# LUB_TCS=" + env["LUB_TCS"] + "\n")
    # The kernel, not this script's exit path, ends what the run starts: lub dies with this driver however it dies
    # (its tcs guard then ends tcs), and as a subreaper this driver gets back whatever a $ line detached (setsid, nohup)
    libc = ctypes.CDLL(None, use_errno=True)
    if libc.prctl(PR_SET_CHILD_SUBREAPER, 1, 0, 0, 0) != 0:
        sys.exit("drive.py: prctl(PR_SET_CHILD_SUBREAPER) failed")
    driver = os.getpid()

    def die_with_driver():
        libc.prctl(PR_SET_PDEATHSIG, signal.SIGKILL, 0, 0, 0)
        if os.getppid() != driver:
            os._exit(1)

    def children():
        pids = set()
        for t in os.listdir(f"/proc/{driver}/task"):
            try:
                pids.update(int(x) for x in pathlib.Path(f"/proc/{driver}/task/{t}/children").read_text().split())
            except FileNotFoundError:
                pass  # a thread that ended (the pump); its children went to the others
        return pids

    def sweep(keep):
        """Kills every child of this driver but keep; what they leave behind comes back as a child and goes next."""
        while kids := children() - keep:
            for k in kids:
                os.kill(k, signal.SIGKILL)
            for k in kids:
                try:
                    os.waitpid(k, 0)
                except ChildProcessError:
                    pass

    # restore_signals=False keeps SIGPIPE ignored in lub, so a closed pipe ends it with exit 1, not a signal.
    # Its own session keeps a terminal's Ctrl-C to this driver, which then stops lub itself
    lub = subprocess.Popen(argv, cwd=game, env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=err,
                           text=True, encoding="utf-8", restore_signals=False, start_new_session=True,
                           preexec_fn=die_with_driver)
    lines = queue.Queue()

    def pump():
        for line in lub.stdout:
            lines.put(line.rstrip("\n"))
        lines.put(None)

    threading.Thread(target=pump, daemon=True).start()

    def shell(sh):
        """Runs a $ line with the same deadline as a command and no stdin; nothing it started outlives it."""
        with tempfile.TemporaryFile("w+", encoding="utf-8", dir=env["TMPDIR"]) as log:
            p = subprocess.Popen(sh, shell=True, cwd=game, env=env, stdin=subprocess.DEVNULL, stdout=log,
                                 stderr=subprocess.STDOUT, start_new_session=True)
            try:
                rc = p.wait(timeout=a.timeout)
            except subprocess.TimeoutExpired:
                rc = None
            sweep({lub.pid})
            p.returncode = rc if rc is not None else -signal.SIGKILL  # the sweep reaped it
            log.seek(0)
            return rc, log.read()

    failed = 0
    stopped = False
    try:
        armed = True
        if requested:
            raise KeyboardInterrupt
        ended = False
        closed = False
        for raw in pathlib.Path(a.script).read_text(encoding="utf-8").splitlines():
            item = raw.strip()
            if not item or item.startswith("#"):
                continue
            if item.startswith("$"):
                sh = item[1:].strip()
                out.write(f"$ {sh}\n")
                out.flush()
                rc, text = shell(sh)
                for l in text.splitlines():
                    out.write(f"  {l}\n")
                out.write(f"= {rc}\n" if rc is not None else f"! did not end in {a.timeout} s; killed\n")
                failed += rc != 0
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
        # What lub writes after the last answer (OnQuit at the end of stdin) still goes to the transcript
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
    except KeyboardInterrupt:
        armed = False
        out.write("! interrupted\n")
        failed += 1
        stopped = True
    except Exception as e:
        armed = False
        # A stop signal can surface as another error from inside the library it landed in (a Condition's lock)
        if requested:
            out.write("! interrupted\n")
        else:
            out.write(f"! drive.py failed: {e!r}\n")
            traceback.print_exc()
        failed += 1
        stopped = True
    finally:
        armed = False  # first, so no signal can cut the end short
        try:
            lub.stdin.close()
        except OSError:
            pass
        if stopped or requested:
            lub.kill()
        # lub closes stdout before its last teardown, so give it a moment to exit with its own code
        try:
            code = lub.wait(timeout=10)
        except subprocess.TimeoutExpired:
            lub.kill()
            code = lub.wait()
        # What lub left (its tcs guard comes back to this subreaper) must not outlive the run
        sweep(set())
        out.write(f"# exit {code}\n")
        out.close()
        err.close()
    try:
        print(f"{proof / (name + '.transcript')}: {failed} failed, lub exit {code}", flush=True)
    except OSError:
        # Whoever read this line left (| head) or it has no room (/dev/full); the transcript holds the result
        os.dup2(os.open(os.devnull, os.O_WRONLY), sys.stdout.fileno())
    sys.exit(0 if failed == 0 and code == 0 else 1)


if __name__ == "__main__":
    main()
