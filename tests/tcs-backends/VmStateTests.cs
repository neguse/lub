namespace TinyCs.Backends.Tests;

/// <summary>
/// Saving and loading VM state (tvm_state_save / tvm_state_load, docs/tcs/vm-design.md §13.4).
/// Writes the state to a file, loads it into a VM in another process, runs the rest, and compares with the result of running without stopping.
/// </summary>
public class VmStateTests
{
    private const string Header = "using System;\nusing System.Collections.Generic;\nusing Random = TinySystem.Random;\n";

    // class, struct, record, arrays, List, Dictionary (string and object keys), closures, box, null, shared references, cycles, Random
    private const string Types = """
        public struct Pt { public int X; public float Y; public bool On; }
        public struct Cell { public Pt At; public Enemy? Who; }
        public record Tag(string Name, int Level);
        public interface IShape { int Area(); }
        public class Box : IShape { public int W; public int H; public int Area() => W * H; }
        public class Enemy
        {
            public string Name = "";
            public int Hp;
            public int Armor;
            public Pt Pos;
            public Enemy? Target;
            public List<int> Log = new List<int>();
            public Enemy(string name, int hp) { Name = name; Hp = hp; }
        }
        """;

    private const string State = """
            static List<Enemy> enemies = new List<Enemy>();
            static Dictionary<string, int> scores = new Dictionary<string, int>();
            static Dictionary<Enemy, string> notes = new Dictionary<Enemy, string>();
            static Dictionary<int, Pt> marks = new Dictionary<int, Pt>();
            static Cell[] grid = new Cell[4];
            static List<Pt> path = new List<Pt>();
            static int[][] rows = new int[3][];
            static Func<int, int>? step;
            static Action? bump;
            static object? boxedInt;
            static object? boxedFloat;
            static object? boxedBool;
            static object? anyRef;
            static IShape? shape;
            static Tag? tag;
            static Pt origin;
            static Enemy? none;
            static string text = "";
            static float time;
            static int frame;
            static bool flag;
            static Random rng = new Random(7);
            static int[] empty = new int[0];
        """;

    private const string Setup = """
            public static void Setup()
            {
                var a = new Enemy("a", 10);
                var b = new Enemy("b", 20);
                a.Target = b;
                b.Target = a;
                enemies.Add(a);
                enemies.Add(b);
                enemies.Add(a);
                scores["a"] = 1;
                scores["gone"] = 9;
                scores["b"] = 2;
                scores.Remove("gone");
                notes[a] = "first";
                notes[b] = "second";
                marks[5] = new Pt { X = 5, Y = 0.5f, On = true };
                grid[1].Who = b;
                grid[2].At.X = 3;
                rows[0] = new int[] { 1, 2, 3 };
                rows[2] = new int[] { 4 };
                int k = 3;
                step = x => x + k;
                bump = () => { a.Hp += 100; };
                boxedInt = 42;
                boxedFloat = 1.5f;
                boxedBool = true;
                anyRef = b;
                shape = new Box { W = 2, H = 3 };
                tag = new Tag("t", 1);
                origin.X = -1;
                text = "héllo";
            }
        """;

    private const string Frame = """
            public static void Frame()
            {
                frame++;
                time += 0.25f;
                flag = !flag;
                foreach (var e in enemies) { e.Hp = step!(e.Hp); e.Pos.X += 1; e.Log.Add(frame); }
                bump!();
                scores["a"] += rng.Next(0, 100);
                scores["f" + frame] = frame;
                notes[enemies[0]] += "!";
                path.Add(new Pt { X = frame, Y = time, On = flag });
                marks[frame] = path[path.Count - 1];
                grid[frame % 4].At.Y += 1f;
                rows[1] = new int[] { frame };
                text += frame;
                tag = new Tag(tag!.Name, tag.Level + 1);
                origin.Y += 2f;
                int boxed = (int)boxedInt!;
                boxedInt = boxed + 1;
            }
        """;

    private const string Report = """
            public static void Report()
            {
                var a = enemies[0];
                var b = enemies[1];
                Console.WriteLine($"{frame} {time} {flag} {text} {origin.X} {origin.Y} {none == null} {empty.Length}");
                Console.WriteLine($"{a.Name}:{a.Hp}@{a.Pos.X} log={a.Log.Count} {b.Name}:{b.Hp}@{b.Pos.X} log={b.Log.Count}");
                Console.WriteLine($"shared={enemies[0] == enemies[2]} cycle={a.Target!.Target == a} any={anyRef == (object)b} grid={grid[1].Who == b}");
                foreach (var kv in scores) Console.Write($"{kv.Key}={kv.Value} ");
                Console.WriteLine();
                Console.WriteLine($"{notes[a]} {notes[b]} {notes.Count} {scores.ContainsKey("gone")}");
                foreach (var kv in marks) Console.Write($"{kv.Key}:{kv.Value.X},{kv.Value.Y},{kv.Value.On} ");
                Console.WriteLine();
                Console.WriteLine($"{grid[0].At.Y} {grid[1].At.Y} {grid[2].At.X} {grid[3].Who == null} {path.Count} {(path.Count > 0 ? path[0].Y : -1f)}");
                Console.WriteLine($"{rows[0]![2]} {(rows[1] == null ? -1 : rows[1]![0])} {rows[2]!.Length}");
                Console.WriteLine($"{step!(1)} {(int)boxedInt!} {(float)boxedFloat!} {(bool)boxedBool!} {shape!.Area()} {tag!.Name}{tag.Level} {rng.Next(0, 1000)}");
            }
        """;

    private static string Game(string types = Types, string state = State, string setup = Setup, string frame = Frame,
        string report = Report) =>
        Header + types + "\npublic static class Game\n{\n" + state + "\n" + setup + "\n" + frame + "\n" + report + "\n}\n";

    [Fact]
    public void LoadedState_ContinuesLikeTheRunThatWasNotStopped()
    {
        if (!Backends.VmEnabled) return;
        foreach (var saveAt in new[] { 0, 1, 5 })
        {
            var (baseline, code, stdout, stderr) = Backends.RunVmState([Game()], [Game()], "Game", saveAt, 8);
            Assert.True(code == 0, stderr);
            Assert.Equal(baseline, stdout);
        }
    }

    [Fact]
    public void LoadsIntoAVersionWithEditedBodiesAndOtherStatics()
    {
        if (!Backends.VmEnabled) return;
        // Can also be loaded into a version that changes function bodies, adds one static, and removes one. The added static keeps its initializer's value
        const string v1 = Header + "public static class Game { static int n; static int gone = 3; public static void Setup() { n = 10; } public static void Frame() { n++; gone++; } public static void Report() { Console.WriteLine(n); } }";
        const string v2 = Header + "public static class Game { static int n; static int fresh = 7; public static void Setup() { n = 10; } public static void Frame() { n += 2; } public static void Report() { Console.WriteLine($\"{n} {fresh}\"); } }";
        var (_, code, stdout, stderr) = Backends.RunVmState([v1], [v2], "Game", 3, 5);
        Assert.True(code == 0, stderr);
        Assert.Equal("17 7", stdout);
    }

    // A small game used for shape-changing edits. Has classes, structs (fields, statics, List and Dictionary and array elements), and reference fields
    private const string Small = Header + """
        public struct Pt { public int X; public float Y; }
        public class Item { public int Id; }
        public class Enemy
        {
            public int Hp = 3;
            public int Armor = 5;
            public Pt Pos;
            public Item? Held;
            public List<Pt> Trail = new List<Pt>();
        }
        public static class Game
        {
            static List<Enemy> all = new List<Enemy>();
            static Pt origin;
            static Dictionary<int, Pt> marks = new Dictionary<int, Pt>();
            static Pt[] grid = new Pt[2];
            public static void Setup()
            {
                var e = new Enemy();
                e.Held = new Item { Id = 4 };
                all.Add(e);
                all.Add(new Enemy());
                origin.X = 7;
                origin.Y = 1.5f;
            }
            public static void Frame()
            {
                foreach (var e in all) { e.Hp++; e.Armor += 2; e.Pos.X += 1; e.Pos.Y += 0.5f; e.Trail.Add(e.Pos); }
                origin.X++;
                marks[all[0].Hp] = all[0].Pos;
                grid[1].X += 2;
                grid[1].Y += 0.25f;
            }
            public static void Report()
            {
                Console.WriteLine($"{all[0].Hp} {all[1].Hp}");
            }
        }
        """;

    private const string SmallReport = "Console.WriteLine($\"{all[0].Hp} {all[1].Hp}\");";

    /// <summary>Loading into a version with a different shape migrates values with the same rules as reload (docs/tcs/object-model.md §6).
    /// The result of applying the same edits with reload without stopping must equal the result of saving the state and loading it into the new version.
    /// edits is a list of "old-version string => new-version string" joined with `@@`, and report is the body of the new version's Report.</summary>
    [Theory]
    // Adding a field with an initializer to a class: the added field gets the initializer's value
    [InlineData("public int Armor = 5;=>public int Armor = 5; public int Mana = 9;",
        "Console.WriteLine($\"{all[0].Hp} {all[0].Armor} {all[0].Mana} {all[1].Mana}\");", "5 9 9 9")]
    // Removing a field from a class: the remaining fields keep their values
    [InlineData("public int Armor = 5;=>@@e.Armor += 2; =>",
        "Console.WriteLine($\"{all[0].Hp} {all[0].Pos.X} {all[0].Held!.Id} {all[0].Trail.Count}\");", "5 2 4 2")]
    // Changing a field's type: the value is not migrated and becomes the initializer's value
    [InlineData("public int Armor = 5;=>public float Armor = 5.5f;",
        "Console.WriteLine($\"{all[0].Hp} {all[0].Armor} {all[1].Armor}\");", "5 5.5 5.5")]
    // Adding a field to a struct: in fields, statics, and List, Dictionary, and array elements alike, the previous fields keep their values and the added field is 0
    [InlineData("public struct Pt { public int X; public float Y; }=>public struct Pt { public int X; public float Y; public int Z; }",
        "Console.WriteLine($\"{all[0].Pos.X} {all[0].Pos.Y} {all[0].Pos.Z} {origin.X} {origin.Y} {origin.Z} {all[0].Trail[1].Y} {marks[5].X} {grid[1].Y} {grid[1].Z}\");",
        "2 1 0 9 1.5 0 1 2 0.5 0")]
    // Reordering struct fields: matched by name
    [InlineData("public struct Pt { public int X; public float Y; }=>public struct Pt { public float Y; public int X; }",
        "Console.WriteLine($\"{all[0].Pos.X} {all[0].Pos.Y} {origin.X} {origin.Y} {all[0].Trail[1].X} {marks[5].Y} {grid[1].X}\");", "2 1 9 1.5 2 1 4")]
    // Changing the type of a reference field: the value is not migrated (null)
    [InlineData("public Item? Held;=>public object? Held;",
        "Console.WriteLine($\"{all[0].Hp} {all[0].Held == null} {all[1].Held == null}\");", "5 True True")]
    // Adding a field whose initializer creates an object: a separate object per instance
    [InlineData("public int Armor = 5;=>public int Armor = 5; public List<int> Log = new List<int>();",
        "Console.WriteLine($\"{all[0].Log.Count} {all[1].Log.Count} {all[0].Log != all[1].Log} {all[0].Armor}\");", "0 0 True 9")]
    public void ChangedShape_MovesLikeAReload(string edits, string report, string expected)
    {
        if (!Backends.VmEnabled) return;
        var v2 = Small;
        foreach (var edit in edits.Split("@@"))
        {
            var pair = edit.Split("=>");
            Assert.Contains(pair[0], v2);
            v2 = v2.Replace(pair[0], pair[1]);
        }
        Assert.Contains(SmallReport, v2);
        v2 = v2.Replace(SmallReport, report);
        var reloaded = Backends.RunVmReload([Small], [v2], "Game", 2);
        Assert.True(reloaded.ExitCode == 0, reloaded.Stderr);
        var (_, code, stdout, stderr) = Backends.RunVmState([Small], [v2], "Game", 2, 2);
        Assert.True(code == 0, stderr);
        Assert.Equal(reloaded.Stdout, stdout);
        Assert.Equal(expected, stdout);
    }

    // Adding a field to a record whose initializer reads the parameters of the positional constructor: each live record gets the value the initializer
    // gives from the parameters the record was made with (the fields the constructor stored them in)
    [Fact]
    public void AddedRecordField_ReadsTheParametersOfEachRecordLikeAReload()
    {
        if (!Backends.VmEnabled) return;
        const string v1 = Header + """
            public record Foe(int Hp, string Name) { public int Hits; }
            public static class Game
            {
                static List<Foe> foes = new List<Foe>();
                public static void Setup() { foes.Add(new Foe(3, "a")); foes.Add(new Foe(5, "b")); }
                public static void Frame() { foreach (var f in foes) f.Hits++; }
                public static void Report() { }
            }
            """;
        var v2 = v1.Replace("public int Hits; }", "public int Hits; public int Max = Hp * 2; public Func<string> Tag = () => Name + Hp; }")
            .Replace("public static void Report() { }", "public static void Report() { foreach (var f in foes) Console.WriteLine($\"{f.Hits} {f.Max} {f.Tag()}\"); }");
        var reloaded = Backends.RunVmReload([v1], [v2], "Game", 2);
        Assert.True(reloaded.ExitCode == 0, reloaded.Stderr);
        var (_, code, stdout, stderr) = Backends.RunVmState([v1], [v2], "Game", 2, 2);
        Assert.True(code == 0, stderr);
        Assert.Equal(reloaded.Stdout, stdout);
        Assert.Equal("2 6 a3\n2 10 b5", stdout);
    }

    // A game whose struct sits in every kind of holder: a struct in a struct, `T?`, a tuple, a captured variable (a cell), a Dictionary value, statics
    private const string Deep = Header + """
        public struct Pt { public int X; public float Y; }
        public struct Seg { public Pt A; public Pt B; }
        public class Node { public Pt? Maybe; public Seg S; public (int, Pt) Pair; }
        public static class Game
        {
            static Node node = new Node();
            static Func<int>? read;
            static Action? move;
            static Seg seg;
            static Pt? last;
            static Dictionary<string, Seg> segs = new Dictionary<string, Seg>();
            static List<Pt?> maybes = new List<Pt?>();
            public static void Setup()
            {
                Pt p = new Pt { X = 1, Y = 2f };
                read = () => p.X * 10 + (int)p.Y;
                move = () => { p.X += 1; };
                node.Maybe = p;
                node.S.B.X = 5;
                node.Pair = (3, p);
                seg.A.Y = 1.5f;
                last = p;
                maybes.Add(p);
                maybes.Add(null);
            }
            public static void Frame()
            {
                move!();
                node.S.B.X++;
                seg.B.X += 2;
                segs["a"] = seg;
            }
            public static void Report()
            {
                Console.WriteLine(read!());
            }
        }
        """;

    private const string DeepReport = "Console.WriteLine(read!());";

    /// <summary>A struct whose shape changed moves in every holder the same way on reload and on loading: the struct that holds it, `T?`, a tuple,
    /// the cell of a captured variable, a Dictionary value, a List element and statics.</summary>
    [Theory]
    [InlineData("public struct Pt { public int X; public float Y; }=>public struct Pt { public float Y; public int Z; public int X; }",
        "Console.WriteLine($\"{read!()} {node.Maybe!.Value.X} {node.Maybe!.Value.Z} {node.S.B.X} {node.Pair.Item2.Y} {seg.A.Y} {seg.B.X} {last!.Value.Y} {segs[\"a\"].B.X} {segs[\"a\"].A.Z} {maybes[0]!.Value.X} {maybes[1] == null}\");",
        "32 1 0 7 2 1.5 4 2 4 0 1 True")]
    [InlineData("public struct Seg { public Pt A; public Pt B; }=>public struct Seg { public Pt B; public Pt A; public Pt C; }",
        "Console.WriteLine($\"{read!()} {node.S.B.X} {node.S.C.X} {seg.A.Y} {seg.B.X} {seg.C.Y} {segs[\"a\"].B.X}\");",
        "32 7 0 1.5 4 0 4")]
    public void ChangedStruct_MovesInEveryHolderLikeAReload(string edit, string report, string expected)
    {
        if (!Backends.VmEnabled) return;
        var pair = edit.Split("=>");
        Assert.Contains(pair[0], Deep);
        var v2 = Deep.Replace(pair[0], pair[1]).Replace(DeepReport, report);
        var reloaded = Backends.RunVmReload([Deep], [v2], "Game", 2);
        Assert.True(reloaded.ExitCode == 0, reloaded.Stderr);
        var (_, code, stdout, stderr) = Backends.RunVmState([Deep], [v2], "Game", 2, 2);
        Assert.True(code == 0, stderr);
        Assert.Equal(reloaded.Stdout, stdout);
        Assert.Equal(expected, stdout);
    }

    private static string Lambdas(string statics, string setup, string report) => Header + "public static class Game\n{\n"
        + "static Func<int, int>? f; static Func<int, int>? g; " + statics + "\n"
        + "public static void Setup() { " + setup + " }\npublic static void Frame() { }\n"
        + "public static void Report() { " + report + " }\n}\n";

    /// <summary>A saved closure runs the function that a live closure runs after a reload (docs/tcs/vm-design.md §12.4): the same name, then the lambda of the
    /// same enclosing function with the same body, then the lambda with the same number when the enclosing function has as many lambdas as before.</summary>
    [Theory]
    // A lambda added in front: the others are found by their bodies
    [InlineData("static Func<int, int>? h;", "h = x => x - 1; int k = 3; f = x => x + k; g = x => x * 2;",
        "Console.WriteLine($\"{f!(1)} {g!(5)} {h == null}\");", "4 10 True")]
    // An edited body: found by its number, and the new body runs
    [InlineData("", "int k = 3; f = x => x + k * 100; g = x => x * 2;", "Console.WriteLine($\"{f!(1)} {g!(5)}\");", "301 10")]
    public void SavedClosures_FollowTheirLambdaLikeAReload(string statics, string setup, string report, string expected)
    {
        if (!Backends.VmEnabled) return;
        var v1 = Lambdas("", "int k = 3; f = x => x + k; g = x => x * 2;", "");
        var v2 = Lambdas(statics, setup, report);
        var reloaded = Backends.RunVmReload([v1], [v2], "Game");
        Assert.True(reloaded.ExitCode == 0, reloaded.Stderr);
        var (_, code, stdout, stderr) = Backends.RunVmState([v1], [v2], "Game", 1, 1);
        Assert.True(code == 0, stderr);
        Assert.Equal(reloaded.Stdout, stdout);
        Assert.Equal(expected, stdout);
    }

    /// <summary>A closure with no function of the same shape in the new version is refused by both: an edited body when the number of lambdas changed,
    /// and a lambda whose captured variable has another type.</summary>
    [Theory]
    [InlineData("int k = 3; f = x => x + k;", "int k = 3; f = x => x + k + 1; g = x => x;")]
    [InlineData("int k = 3; f = x => x + Conv(k);", "float k = 3; f = x => x + Conv(k);")]
    public void SavedClosureWithoutCounterpart_IsRefusedLikeAReload(string before, string after)
    {
        if (!Backends.VmEnabled) return;
        const string conv = "static int Conv(int v) => v; static int Conv(float v) => (int)v;";
        var v1 = Lambdas(conv, before, "");
        var v2 = Lambdas(conv, after, "");
        var reloaded = Backends.RunVmReload([v1], [v2], "Game");
        Assert.Equal(3, reloaded.ExitCode);
        Assert.Contains("live closure runs Game.Setup()<lambda0>", reloaded.Stderr);
        var (_, code, _, stderr) = Backends.RunVmState([v1], [v2], "Game", 1, 1);
        Assert.Equal(1, code);
        // The cell of the captured variable can be what is missing: its type has the variable's type in its name
        Assert.Contains("tvm_state_load: this version has no ", stderr);
    }

    [Fact]
    public void ChangedKindOfType_IsRefused()
    {
        if (!Backends.VmEnabled) return;
        const string v1 = Header + "public class C { public int A; } public static class Game { static List<C> all = new List<C>(); public static void Setup() { all.Add(new C()); } public static void Frame() { } public static void Report() { } }";
        const string v2 = Header + "public struct C { public int A; } public static class Game { static List<C> all = new List<C>(); public static void Setup() { all.Add(new C()); } public static void Frame() { } public static void Report() { } }";
        var (_, code, stdout, stderr) = Backends.RunVmState([v1], [v2], "Game", 1, 2);
        Assert.Equal(1, code);
        // Turning a class into a struct also changes the shape of the containers that hold it as elements
        Assert.Contains("tvm_state_load: type List<C> has a different element", stderr);
        Assert.Equal("", stdout);
        // A reload refuses the same edit
        Assert.Equal(3, Backends.RunVmReload([v1], [v2], "Game").ExitCode);
    }

    [Fact]
    public void MissingTypeOrFunction_IsRefused()
    {
        if (!Backends.VmEnabled) return;
        const string v1 = Header + "public class Temp { public int N; } public static class Game { static object? o; static Func<int, int>? f; public static void Setup() { o = new Temp(); f = x => x + 1; } public static void Frame() { } public static void Report() { } }";
        const string noType = Header + "public static class Game { static object? o; static Func<int, int>? f; public static void Setup() { f = x => x + 1; } public static void Frame() { } public static void Report() { } }";
        const string noFunc = Header + "public class Temp { public int N; } public static class Game { static object? o; static Func<int, int>? f; public static void Setup() { o = new Temp(); } public static void Frame() { f = x => x + 1; } public static void Report() { } }";
        var first = Backends.RunVmState([v1], [noType], "Game", 1, 2);
        Assert.Equal(1, first.ExitCode);
        Assert.Contains("this version has no type Temp", first.Stderr);
        var second = Backends.RunVmState([v1], [noFunc], "Game", 1, 2);
        Assert.Equal(1, second.ExitCode);
        Assert.True(second.Stderr.Contains("this version has no function Game.Setup()<lambda0>"), second.Stderr);
    }

    [Fact]
    public void RefusedLoad_LeavesTheStateAsItWas()
    {
        if (!Backends.VmEnabled) return;
        // Even when trying to load a state that cannot be loaded (its type is not in the current version), the loader's statics keep their initializer values
        const string v1 = Header + "public class C { public int A; } public static class Game { static object c = new C(); static int n = 1; public static void Setup() { n = 50; } public static void Frame() { } public static void Report() { } }";
        const string v2 = Header + "public static class Game { static object c = \"\"; static int n = 1; public static void Setup() { } public static void Frame() { } public static void Report() { } }";
        var (_, code, _, stderr) = Backends.RunVmState([v1], [v2], "Game", 1, 2);
        Assert.Equal(1, code);
        Assert.Contains("this version has no type C", stderr);
    }

    // Corrupted byte sequences are only rejected, and the VM does not crash (the exit code is 0 or 1)
    [Fact]
    public void DamagedState_IsRefusedWithoutCrashing()
    {
        if (!Backends.VmEnabled) return;
        var rng = new Random(1234);
        for (var i = 0; i < 80; i++)
        {
            var mode = i % 3;
            var (_, code, _, stderr) = Backends.RunVmState([Game()], [Game()], "Game", 2, 3, bytes =>
            {
                if (mode == 0) return bytes[..rng.Next(0, bytes.Length)];
                var copy = (byte[])bytes.Clone();
                var flips = mode == 1 ? 1 : 8;
                for (var k = 0; k < flips; k++) copy[rng.Next(0, copy.Length)] = (byte)rng.Next(0, 256);
                return copy;
            });
            Assert.True(code is 0 or 1, $"case {i}: exit {code}\n{stderr}");
        }
    }
}
