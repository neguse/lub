#!/usr/bin/env python3
"""Sends a command file to a lub started with --virtual, one line at a time, and prints the transcript.
  drive.py <file.cmds> <proof dir> -- <lub> <path>/<Entry>.csproj --virtual [more lub arguments]
The game reads its assets from its project, wherever this runs. The $ lines run here: run it where they edit.
A relative "capture" path of a command is written under <proof dir>.
Lines of the file:
  {"cmd":...}   sent to lub; the next line is sent once lub has answered it
  $ <shell>     run in the current directory before the next command (edit a source file, then wait for the reload)
  # ...         a comment; blank lines are skipped
Prints > for a line sent, < for a line lub wrote, $ for a shell line and = for its exit code.
Exits 0 only when every command answered ok, every shell line exited 0 and lub exited 0.
There is no timeout here: lub ends a game that stops answering, and `timeout` bounds the rest.
"""
import json, os, subprocess, sys

def main():
    if len(sys.argv) < 5 or sys.argv[3] != "--":
        sys.exit(__doc__)
    proof = os.path.abspath(sys.argv[2])
    lub = subprocess.Popen(sys.argv[4:], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
    failed = 0
    for line in open(sys.argv[1], encoding="utf-8"):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        if line.startswith("$"):
            print(line, flush=True)
            code = subprocess.run(line[1:].strip(), shell=True, stdin=subprocess.DEVNULL).returncode
            print("=", code, flush=True)
            failed += code != 0
            continue
        command = json.loads(line)
        if "capture" in command:
            command["capture"] = os.path.join(proof, command["capture"])
            line = json.dumps(command, ensure_ascii=False, separators=(",", ":"))
        print(">", line, flush=True)
        try:
            lub.stdin.write(line + "\n")
            lub.stdin.flush()
        except BrokenPipeError:
            # lub has ended (it says why on stderr)
            failed += 1
            break
        # Events come before the answer; the answer is the line with "ok"
        for out in lub.stdout:
            print("<", out.rstrip("\n"), flush=True)
            if "ok" in json.loads(out):
                failed += json.loads(out)["ok"] is not True
                break
        else:
            failed += 1
            break
    try:
        lub.stdin.close()
    except BrokenPipeError:
        pass
    for out in lub.stdout:
        print("<", out.rstrip("\n"), flush=True)
    code = lub.wait()
    print(f"# {failed} failed, lub exit {code}", flush=True)
    sys.exit(1 if failed or code else 0)

main()
