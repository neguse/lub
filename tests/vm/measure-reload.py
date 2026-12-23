#!/usr/bin/env python3
"""How long it takes from saving a file until a frame has run with the new code.

    tests/vm/measure-reload.py [--lub build/lub] [--saves 15] [--lines 500,5000,20000] [--file 500] [--kind number,part] [-- options of lub]

Makes a game of so many lines, `--file` of them in each file, runs it with `lub Game.csproj --headless`, and saves one of its files again and again, each time at another
moment of the frame. The clock starts before the file is opened for writing. The game says which code a frame ran at the start of the next
frame, so it stops after that frame has ended. `number` changes a number in one function, `part` gives a new part to a record struct that the
whole program holds in lists. For each kind: the least, the median and the most, in milliseconds, and of these what lub says it needed itself.
"""
import argparse
import random
import re
import statistics
import subprocess
import tempfile
import threading
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

GAME = """using Lub;

class Game : IGame
{{
    List<IRoom> rooms = [];
    int ran = -1;
    int told = -1;

    public void Init()
    {{
        App.Config(new ConfigOptions {{ Width = 64, Height = 64 }});
        Rooms.Fill(rooms);
    }}

    public void Frame(float dt)
    {{
        if (told != ran)
        {{
            Console.WriteLine($"ran {{ran}}");
            told = ran;
        }}
        var sum = 0;
        foreach (var room in rooms)
        {{
            room.Step(dt);
            sum += room.Weight();
        }}
        ran = sum;
        Gfx.BeginPass(new PassOptions {{ Target = Gfx.MainTex, ClearColor = new Color(0, sum % 256 / 255.0f, 0) }});
        Gfx.EndPass();
    }}
}}
"""

# One class of a game as people write them: values in lists, loops, texts, a switch, calls to others. 60 lines.
ROOM = """
enum Mood{n} {{ Calm, Awake, Angry }}

record struct Guest{n}(int Id, Vec2 At, float Hunger, Mood{n} Mood)
{{
    public bool IsIn(Area{n} area) => At.X >= area.From.X && At.X < area.To.X && At.Y >= area.From.Y && At.Y < area.To.Y;
}}

record struct Area{n}(Vec2 From, Vec2 To);

class Room{n} : IRoom
{{
    const int Most = 6;
    List<Guest{n}> guests = [];
    Dictionary<string, int> visits = [];
    Area{n} area = new Area{n}(new Vec2({n}, 0), new Vec2({n} + 40, 30));
    float time = 0;
    string sign = "";

    public int Weight()
    {{
        return 0;
    }}

    public void Step(float dt)
    {{
        time += dt;
        if (guests.Count < Most) Enter(guests.Count);
        for (var i = 0; i < guests.Count; i++)
        {{
            var guest = guests[i];
            var speed = guest.Mood switch {{ Mood{n}.Calm => 1.0f, Mood{n}.Awake => 2.5f, Mood{n}.Angry => 6.0f }};
            var angle = time * speed + guest.Id;
            guests[i] = guest with {{ At = new Vec2(guest.At.X + Math.Cos(angle) * dt, guest.At.Y + Math.Sin(angle) * dt), Hunger = guest.Hunger + dt }};
            if (guest.Hunger > 10 && guest.Mood != Mood{n}.Angry) Upset(i);
        }}
        if (guests.Count == Most && sign == "") sign = Describe();
    }}

    void Enter(int id)
    {{
        var name = $"guest {{id}}";
        visits[name] = (visits.GetOrNull(name) ?? 0) + 1;
        guests.Add(new Guest{n}(id, new Vec2(area.From.X + id, 1), id * 0.5f, id % 2 == 0 ? Mood{n}.Calm : Mood{n}.Awake));
    }}

    void Upset(int at)
    {{
        var guest = guests[at];
        guests[at] = guest with {{ Mood = Mood{n}.Angry, Hunger = 0 }};
    }}

    string Describe()
    {{
        List<string> words = [];
        foreach (var guest in guests)
            if (guest.IsIn(area)) words.Add($"{{guest.Id}} at {{guest.At.X:F1}}");
        return words.Count == 0 ? "nobody" : words.Join(", ");
    }}
}}
"""


class Program:
    """The files of a game with about so many lines."""

    def __init__(self, folder: Path, lines: int, file: int):
        self.folder = folder
        self.sum = 0
        self.parts = 0
        folder.mkdir(parents=True)
        (folder / "Game.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk" />\n')
        (folder / "Game.cs").write_text(GAME.format())
        each = ROOM.count("\n")
        count = max(1, (lines - GAME.count("\n")) // (each + 1))
        fill = "\n".join(f"        rooms.Add(new Room{n} {{ }});" for n in range(count))
        (folder / "Rooms.cs").write_text(
            f"interface IRoom\n{{\n    void Step(float dt);\n    int Weight();\n}}\n\nstatic class Rooms\n{{\n    public static void Fill(List<IRoom> rooms)\n    {{\n{fill}\n    }}\n}}\n")
        self.files = []
        together = max(1, file // each)
        for first in range(0, count, together):
            path = folder / f"Rooms{first}.cs"
            path.write_text("using Lub;\n" + "".join(ROOM.format(n=n) for n in range(first, min(first + together, count))))
            self.files.append(path)
        self.lines = sum(len(f.read_text().splitlines()) for f in folder.glob("*.cs"))
        self.size = sum(f.stat().st_size for f in folder.glob("*.cs"))

    def edit(self, kind: str, chance: random.Random):
        """A new text for one of the files, after which the game says another number."""
        path = chance.choice(self.files)
        text = path.read_text()
        at = chance.choice(list(re.finditer(r"        return (\d+);", text)))
        text = f"{text[:at.start(1)]}{int(at[1]) + 1}{text[at.end(1):]}"
        self.sum += 1
        if kind == "part":
            self.parts += 1
            at = chance.choice(list(re.finditer(r"record struct Guest\d+\([^)]*", text)))
            text = f"{text[:at.end()]}, int Part{self.parts} = {self.parts}{text[at.end():]}"
        return path, text


class Lub:
    """lub with a game. `ran` waits for a number that the game says, `took` for what lub wrote about its reloads."""

    def __init__(self, command, folder: Path):
        self.process = subprocess.Popen(command, cwd=folder, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, bufsize=1)
        self.said = {}
        self.log = []
        self.failed = False
        self.news = threading.Condition()
        for stream in (self.process.stdout, self.process.stderr):
            threading.Thread(target=self.read, args=(stream,), daemon=True).start()

    def read(self, stream):
        for line in stream:
            now = time.perf_counter()
            with self.news:
                if line.startswith("ran "):
                    self.said[int(line[4:])] = now
                else:
                    self.log.append(line.rstrip())
                    self.failed = self.failed or "because of this:" in line or "starts again" in line
                self.news.notify_all()

    def ran(self, number: int, limit: float) -> float:
        with self.news:
            if not self.news.wait_for(lambda: number in self.said or self.failed or self.process.poll() is not None, limit) or number not in self.said:
                raise SystemExit(f"no frame ran with the code of save {number}. lub wrote:\n" + "\n".join(self.log[-30:]))
            return self.said[number]

    def took(self, since: int, count: int) -> list:
        """The milliseconds of the reloads that lub wrote after the first `since` lines. They come through another pipe than what the game says, so the last may be late."""
        with self.news:
            found = lambda: [float(m[1]) for m in (re.match(r"lub: reloaded .* \(([\d.]+) ms\)", line) for line in self.log[since:]) if m]
            self.news.wait_for(lambda: len(found()) >= count, 5)
            return found()


def row(name: str, values) -> str:
    return f"{name:<44} {len(values):>5} {min(values):>8.1f} {statistics.median(values):>8.1f} {max(values):>8.1f}"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--lub", default=str(ROOT / "build" / "lub"))
    parser.add_argument("--saves", type=int, default=15)
    parser.add_argument("--lines", default="500,5000,20000")
    parser.add_argument("--file", type=int, default=500, help="about how many lines one file has")
    parser.add_argument("--kind", default="number,part")
    parser.add_argument("--memory", action="store_true", help="print what the process of lub keeps in memory after the saves")
    parser.add_argument("rest", nargs="*")
    options = parser.parse_args()
    command = [str(Path(options.lub).resolve()), "Game.csproj", "--headless", *options.rest]
    print(f"{'milliseconds':<44} {'saves':>5} {'least':>8} {'median':>8} {'most':>8}", flush=True)
    for lines in options.lines.split(","):
        with tempfile.TemporaryDirectory() as temporary:
            program = Program(Path(temporary) / "game", int(lines), options.file)
            chance = random.Random(1)
            begin = time.perf_counter()
            lub = Lub(command, program.folder)
            try:
                started = (lub.ran(0, 120) - begin) * 1000
                print(row(f"{program.lines} lines: the start of lub", [started]), flush=True)
                for kind in options.kind.split(","):
                    waits = []
                    first = len(lub.log)
                    for _ in range(options.saves):
                        time.sleep(0.2 + chance.random() * 0.05)
                        path, text = program.edit(kind, chance)
                        begin = time.perf_counter()
                        path.write_text(text)
                        waits.append((lub.ran(program.sum, 60) - begin) * 1000)
                    own = lub.took(first, options.saves)
                    if len(own) != options.saves:
                        raise SystemExit(f"{len(own)} reloads for {options.saves} saves. lub wrote:\n" + "\n".join(lub.log[-30:]))
                    print(row(f"{program.lines} lines: {kind}, save to frame", waits))
                    print(row(f"{program.lines} lines: {kind}, of it the reload", own), flush=True)
                if options.memory:
                    status = Path(f"/proc/{lub.process.pid}/status").read_text()
                    print(f"{program.lines} lines: " + ", ".join(" ".join(line.split()) for line in status.splitlines() if line.startswith(("VmRSS", "VmHWM"))))
            finally:
                lub.process.terminate()
                lub.process.wait(20)


if __name__ == "__main__":
    main()
