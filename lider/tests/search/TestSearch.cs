// Search for files and declarations (Search, Declarations).
//   - Declarations pick up types, methods, constructors, properties, and fields. Things inside strings, comments, bodies, and initializers, and enum members, are not picked up
//   - Typing narrows the candidates, and both files and declarations can be looked up in the same field
//   - Choosing with up/down opens a tab provisionally, and Escape closes it and restores the focus and cursor
//   - Return moves to the line of the chosen declaration and closes, and a file that already has a tab does not get another tab
//   - Pressing on the search board does not reach the window below
//   - Return with no candidates goes back to the state before opening, the same as Escape
//   - Declarations are not reloaded while typing, but after typing ends
//   - GoTo jumps to the declaration of the name, and Ctrl+- goes back. A missing name does not move
//   - F12 jumps if the word at the cursor has one declaration, and if there is none, opens search with that word entered. Ctrl+- goes back to the place before the jump
using Lub;
using LiderCore;
using LiderEditor;

class TestSearch : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int boardAt = 0;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        var w = lider.Work();
        if (frames == 1)
        {
            ScanDeclarations();
            w.FocusOn(Options.TestFile);
            lider.Search().Open(w);
            return;
        }
        lider.Search().Refresh(w);
        if (frames < 5)
            return;
        if (boardAt > 0)
        {
            if (frames == boardAt)
                PressBoard(w);
            return;
        }
        var s = lider.Search();
        var first = lider.FocusFile();
        Test.Check(s.Results.Count >= 2, "the files are not listed before typing");
        foreach (var r in s.Results)
            Test.Check(r.Line < 0, "a declaration is listed before typing");

        TypeIn(w, "bcn");
        var listed = "";
        foreach (var r in s.Results)
            listed = $"{listed}{r.Text} ";
        Test.Check(listed.Contains("Beacon.cs ") && !listed.Contains("Target"), $"a file is not found: {listed}");
        s.Backspace(w);
        s.Backspace(w);
        s.Backspace(w);
        TypeIn(w, "bcn blnk");
        Test.Check(s.Results.Count == 1 && s.Results[0].Text == "Beacon.Blink" && s.Results[0].Where == "Beacon.cs:4", "a declaration is not found");

        var count = lider.FocusWindow().Code().Tabs.Count;
        s.Move(w, 1);
        Test.Check(lider.FocusWindow().Code().Tabs.Count == count + 1 && lider.FocusFile().Path.EndsWith("Beacon.cs") && lider.FocusFile().Line() == 3, "selecting did not preview the place");
        s.Cancel(w);
        Test.Check(!s.Shown && lider.FocusWindow().Code().Tabs.Count == count && lider.FocusFile() == first, "Escape did not go back");

        s.Open(w);
        TypeIn(w, "swep");
        var line = lider.FocusFile().Line();
        s.Move(w, 0);
        Test.Check(lider.FocusWindow().Code().Tabs.Count == count && lider.FocusFile().Line() == 5, $"selecting in an open file moved to {lider.FocusFile().Line()}");
        s.Cancel(w);
        Test.Check(lider.FocusFile().Line() == line, "Escape did not put the cursor back");

        // A provisionally opened tab does not remain even if Return is pressed after the candidates run out
        s.Open(w);
        TypeIn(w, "bcn blnk");
        s.Move(w, 1);
        TypeIn(w, "zzzz");
        s.Commit(w);
        Test.Check(!s.Shown && lider.FocusWindow().Code().Tabs.Count == count && lider.FocusFile() == first, "Return with no results kept the preview");

        // Not reloaded right after typing, but reloaded when search is opened
        var lastType = first;
        lastType.MoveTo(0, 0);
        lastType.Type("class Fresh { int Typed; }\n");
        s.Refresh(w);
        Test.Check(s.Find("Fresh.Typed") == null, "a keystroke rescanned at once");
        s.Open(w);
        Test.Check(s.Find("Fresh.Typed") != null, "opening the search did not rescan");
        s.Cancel(w);
        lastType.Type("");
        Ed.SetCursor(lastType.Id, 1, 1);
        for (var i = 0; i < 27; i++)
            Ed.Press(Key.Delete);
        lastType.Sync();
        s.Open(w);
        s.Cancel(w);

        s.Open(w);
        TypeIn(w, "rdr rnge");
        s.Commit(w);
        Test.Check(!s.Shown && lider.FocusFile() == first && lider.FocusFile().Line() == 3, "Return did not move to the declaration");

        // Opening a tab and confirming keeps the tab
        s.Open(w);
        TypeIn(w, "bcn");
        s.Commit(w);
        Test.Check(lider.FocusWindow().Code().Tabs.Count == count + 1 && lider.FocusFile().Path.EndsWith("Beacon.cs"), "Return did not open the file");
        // Ctrl+- goes back to the place before confirming (the tab stays open)
        w.Back();
        Test.Check(lider.FocusFile() == first && lider.FocusFile().Line() == 3, "going back did not return to the place before Return");
        w.Back();
        Test.Check(lider.FocusFile().Line() == line, $"going back twice did not return: {lider.FocusFile().Line()}");
        w.Back();
        Test.Check(lider.FocusFile().Line() == line, "going back with no history moved the cursor");

        Test.Check(Search.WordAt("foo.Bar(x)", 5) == "Bar" && Search.WordAt("foo.Bar(x)", 7) == "Bar" && Search.WordAt("a  b", 2) == "", "the word at the cursor");
        w.FocusOn(Options.TestFile);
        lider.FocusFile().MoveTo(1, 22);
        s.Jump(w);
        Test.Check(!s.Shown && lider.FocusFile().Line() == 1, "F12 on a type did not jump to its one declaration");
        lider.FocusFile().MoveTo(0, 0);
        s.Jump(w);
        Test.Check(s.Shown && s.Query == "", $"F12 on a comment did not open the search: {s.Query}");
        s.Cancel(w);
        lider.FocusFile().MoveTo(7, 10);
        s.Jump(w);
        Test.Check(s.Shown && s.Query == "return", $"F12 on a word with no declaration did not open the search: {s.Query}");
        s.Cancel(w);

        lider.FocusFile().MoveTo(0, 0);
        var before = lider.FocusFile();
        s.GoTo(w, "Beacon.Blink");
        Test.Check(lider.FocusFile().Path.EndsWith("Beacon.cs") && lider.FocusFile().Line() == 3, "GoTo did not jump to the declaration");
        s.GoTo(w, "Nothing");
        Test.Check(lider.FocusFile().Path.EndsWith("Beacon.cs") && lider.FocusFile().Line() == 3, "GoTo moved for a missing name");
        w.Back();
        Test.Check(lider.FocusFile() == before && before.Line() == 0, "going back after GoTo did not return");
        // Pressing on the search board only closes it, and the cursor of the window below does not move
        s.Open(w);
        boardAt = frames + 3;
    }

    void PressBoard(Workspace w)
    {
        var s = lider.Search();
        var (sw, sh) = Gfx.Size();
        lider.FocusFile().MoveTo(2, 0);
        lider.MouseDown(sw * 0.5f, sh * 0.14f);
        Test.Check(!s.Shown, "pressing the board did not close the search");
        Test.Check(lider.FocusFile().Line() == 2, $"the press went through the board to the window: {lider.FocusFile().Line()}");
        lider.MouseUp(sw * 0.5f, sh * 0.14f);
        Test.Pass();
    }

    void TypeIn(Workspace w, string text)
    {
        foreach (var letter in text.Chars())
            lider.Search().Type(w, letter);
    }

    void ScanDeclarations()
    {
        List<string> lines = [
            "using System;",
            "namespace Game.Core;",
            "// class Commented { }",
            "[Serializable]",
            "public class Outer<T> : Base where T : class",
            "{",
            "    public const string Text = \"class Quoted { void No() { } }\";",
            "    static readonly List<float> Colors = new List<float> { 1, 2 };",
            "    public int Size { get; private set; }",
            "    public Outer(int a = 1) { var inner = 2; }",
            "    public int Twice(int x) => x * 2;",
            "    public static List<int> Make<U>(U u)",
            "    {",
            "        int local = 0;",
            "        if (local == 0) { Call(); }",
            "        return null;",
            "    }",
            "    public (int, int) Pair() { return (1, 2); }",
            "    public static Outer<T> operator +(Outer<T> a, Outer<T> b) => a;",
            "    public int this[int i] => i;",
            "    public enum Kind { One, Two = 2 }",
            "    /* void Hidden() { } */",
            "    struct Inner",
            "    {",
            "        char Brace = '{';",
            "        void Deep() { }",
            "    }",
            "}",
            "interface IThing { void Act(); }",
            "class Kid : Outer {",
            "    public Kid(int a) : base(a) { }",
            "    public Kid() : this(1) { }",
            "    public T Make2<T>() where T : new() { return new T(); }",
            "    char Quote = '\\u0041'; int After;",
            "}",
            "record struct Point(int X);",
        ];
        var got = "";
        foreach (var d in Declarations.Scan(lines))
            got = $"{got}{d.Name}:{d.Line} ";
        var want = "Outer:4 Outer.Text:6 Outer.Colors:7 Outer.Size:8 Outer.Outer:9 Outer.Twice:10 Outer.Make:11 Outer.Pair:17 Outer.Kind:20 Outer.Inner:22 Outer.Inner.Brace:24 Outer.Inner.Deep:25 IThing:28 IThing.Act:28 Kid:29 Kid.Kid:30 Kid.Kid:31 Kid.Make2:32 Kid.Quote:33 Kid.After:33 Point:35 ";
        Test.Check(got == want, $"got {got}\nwant {want}");
        Test.Check(Declarations.Scan(["class A {", "  const int B = 1;", "  int C = 2;", "}"])[1].Const
            && !Declarations.Scan(["class A {", "  const int B = 1;", "  int C = 2;", "}"])[2].Const, "a const field is not marked");
        Test.Check(Declarations.Scan(["class A {", "  int C = 2;", "}"])[0].IsType
            && !Declarations.Scan(["class A {", "  int C = 2;", "}"])[1].IsType, "a type is not marked");
        var kinds = Declarations.Scan(["class A {", "  int F = 1;", "  int P { get; set; }", "  void M() { }", "  int E() => 1;", "}"]);
        Test.Check(!kinds[1].IsCode && kinds[2].IsCode && kinds[3].IsCode && kinds[4].IsCode, "the code declarations are not marked");
    }
}
