// The declarations that are read from the text of a file (DeclarationReader).
//   - Types, methods, and fields are picked up, with their kind and the lines that they go from and to. Things in strings, comments, bodies, and initial values, the cases of an enum, and operators are not
//   - A reader that has read another version of the text finds the same as one that has not, whatever line is added or missing
//   - ChangedValues names the fields of objects whose initial value is another one, and no field whose value only moved or got other spaces
using Lub;
using LiderCore;

class TestDeclarations : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
        List<string> lines = [
            "using Lub;",
            "namespace Game;",
            "// class Commented { }",
            "class Outer : IThing",
            "{",
            "    public const string Text = \"class Quoted { void No() { } }\";",
            "    static readonly List<float> Colors = [1, 2];",
            "    public required int Size;",
            "    public int Twice(int x) => x * 2;",
            "    public static List<U> Make<U>(U u) where U : struct",
            "    {",
            "        int local = 0;",
            "        if (local == 0) { Call(); }",
            "        return [];",
            "    }",
            "    public (int, int) Pair() { return (1, 2); }",
            "    public static Outer operator +(Outer a, Outer b) => a;",
            "    /* void Hidden() { } */",
            "    public void Act() { }",
            "}",
            "interface IThing { void Act(); }",
            "enum Kind { One, Two = 2 }",
            "static partial class Native {",
            "    static int Quote = '\\u0041'; static int After = '{';",
            "    public static partial void Beep(int a);",
            "}",
            "record struct Point(int X);",
            "union Shape(Point, Outer)",
            "{",
            "    public int Corners() => 4;",
            "    string text = \"\"\"",
            "        ; class Quoted {",
            "        \"\"\";",
            "    List<int>",
            "        table = [",
            "            1, 2, // }",
            "            3,",
            "        ];",
            "}",
        ];
        Same(Shown(new DeclarationReader { }.Read(lines)), [
            "Type Outer 3-4", "Const Outer.Text 5-5", "Static Outer.Colors 6-6", "Field Outer.Size 7-7", "Method Outer.Twice 8-8", "Method Outer.Make 9-10", "Method Outer.Pair 15-15", "Method Outer.Act 18-18",
            "Type IThing 20-20", "Method IThing.Act 20-20", "Type Kind 21-21", "Type Native 22-22", "Static Native.Quote 23-23", "Static Native.After 23-23", "Method Native.Beep 24-24",
            "Type Point 26-26", "Type Shape 27-28", "Method Shape.Corners 29-29", "Field Shape.text 30-32", "Field Shape.table 33-37",
        ], "every kind of declaration");
        ReadOtherVersions(lines);
        CompareValues();
        Test.Pass();
    }

    public void Frame(float dt)
    {
        Test.CheckError();
    }

    void ReadOtherVersions(List<string> lines)
    {
        var reader = new DeclarationReader { };
        List<string> added = ["", "/*", "*/", "\"\"\"", "{", "}", ";", "(", "int X = 3;", "class Y {", "static"];
        for (var i = 0; i <= lines.Count; i++)
            foreach (var line in added)
            {
                Read(reader, [.. lines.Take(i), line, .. lines.Skip(i)], $"\"{line}\" in front of line {i}");
                Read(reader, [.. lines.Take(i), .. lines.Skip(i + 1)], $"no line {i}");
            }
        Read(reader, [], "an empty text");
        Read(reader, lines, "the whole text again");
    }

    static void Read(DeclarationReader reader, List<string> text, string what) =>
        Same(Shown(reader.Read(text)), Shown(new DeclarationReader { }.Read(text)), what);

    static List<string> Shown(List<Declaration> declarations) => declarations.Select(d => $"{d.Kind} {d.Name} {d.Line}-{d.End}");

    void CompareValues()
    {
        List<string> before = [
            "class A",
            "{",
            "    int same = 1;",
            "    int other = 2;",
            "    static int once = 3;",
            "    const int Never = 4;",
            "    List<int> table = [",
            "        1,",
            "        2,",
            "    ];",
            "    string name = \"a;b\"; int behind = 5;",
            "    int none;",
            "}",
        ];
        List<string> after = [
            "class A",
            "{",
            "    // One more line",
            "    int  same  =  1; // 2",
            "    int other = 20;",
            "    static int once = 30;",
            "    const int Never = 40;",
            "    List<int> table = [",
            "        1,",
            "        3,",
            "        2,",
            "    ];",
            "    string name = \"a;c\"; int behind = 5;",
            "    int none = 6;",
            "    int added = 7;",
            "}",
        ];
        var reader = new DeclarationReader { };
        Same(reader.ChangedValues(before, after), ["A.other", "A.table", "A.name", "A.none"], "many changes");
        Same(reader.ChangedValues(after, after), [], "no change");
        List<string> longer = [.. before.Take(8), "        9,", .. before.Skip(8)];
        Same(reader.ChangedValues(before, longer), ["A.table"], "a line in the middle of a value");
        Same(reader.ChangedValues(longer, before), ["A.table"], "a line less in the middle of a value");
    }

    static void Same(List<string> got, List<string> want, string what) =>
        Test.Check(got.Join("\n") == want.Join("\n"), $"{what}: got\n{got.Join("\n")}\nwant\n{want.Join("\n")}");
}
