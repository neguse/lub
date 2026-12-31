// Writing the arguments of a call: what the call takes stands beside it, and the names that fit are listed. They come from the tcs in lub, so the test has a game of its own (game/).
//   - A name that is put in brings with it what always stands behind it: ( or () of a method, { or ( of a new value, = of a field that is set, and a space behind size:
//     Who types that as well, out of habit, does not get it twice. What stands there already is not put there again
//   - Between the ( ) the parameters are seen, and which one is written now: also in a call within another one, behind a name with a : and on further lines
//   - Moving the cursor alone shows no call. One that is seen goes with the cursor, and closes when that is in no ( )
//   - Escape closes the list first, and then the call, which stays closed up to its )
//   - Where only a name can stand, those that fit are listed before anything is typed. None is chosen then, so Enter breaks the line. Tab puts in the first one
//   - tcs is asked once for each argument
//   - The call is drawn above the line, with its ( above that of the text, and below the line where there is no room. The list is not in front of it, and neither covers the line
//   - A press on it does not reach the text behind it
using Lub;
using LiderCore;
using LiderEditor;

class TestArguments : IGame
{
    // The empty line of Game.cs
    const int Empty = 16;
    bool ran = false;
    DocView view = new DocView { Doc = new Doc { }, Metrics = new Metrics { } };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (ran)
            return;
        ran = true;
        Ed.OpenGame("game/Game.csproj");
        view = Ed.Open("game/Game.cs");
        PuttingIn();
        Habit();
        Between();
        Moving();
        Closing();
        Listing();
        Lines();
        Asking();
        Nowhere();
        Placed();
        Low();
        ByMouse();
        Test.Pass();
    }

    // Types text into the empty line, behind 8 spaces
    void Write(string text)
    {
        while (Ed.LineCount(view) > 18)
            Ed.Ctrl(Key.Z);
        Ed.Select(view, Empty, 1, Empty, 1000);
        Ed.Insert(view, "        ");
        Ed.Step();
        Is(Ed.Call(), "", "the call in an empty line");
        Ed.Type(text);
    }

    void CheckLine(string text, string what) => Is(Ed.Line(view, Empty), $"        {text}", what);
    static void Is(string got, string want, string what) => Test.Check(got == want, $"{what}: '{got}', want '{want}'");

    void PuttingIn()
    {
        Write("Board.P");
        Ed.Press(Key.Enter);
        CheckLine("Board.Put(", "a method");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "the call behind a method that was put in");
        Write("Board.Cl");
        Ed.Press(Key.Tab);
        CheckLine("Board.Clear()", "a method that takes nothing");
        Is(Ed.Call(), "", "the call behind its ( )");
        Write("Board.Put(si");
        Ed.Press(Key.Tab);
        CheckLine("Board.Put(size: ", "the name of an argument");
        Is(Ed.Call(), "Put(Animal kind, Dot at, [float size = 1])", "the call behind the name of an argument");
        Write("Board.Draw(Fig");
        Ed.Press(Key.Tab);
        CheckLine("Board.Draw(new Figure { ", "a new object");
        Is(Ed.Names(), "At Kind Size", "what it can get");
        Ed.Press(Key.Tab);
        CheckLine("Board.Draw(new Figure { At = ", "a field that is set");
        Ed.Type("Dot");
        Is(Ed.ChosenName(), "new Dot", "the first name for Dot");
        Ed.Press(Key.Tab);
        CheckLine("Board.Draw(new Figure { At = new Dot(", "a new value");
        Is(Ed.Call(), "new Dot([float X], float Y)", "the call behind new Dot");
        // What stands there already
        Write("Board.Pu(1);");
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Left);
        Ed.Type("t");
        Ed.Press(Key.Tab);
        CheckLine("Board.Put(1);", "a method in front of a (");
        Ed.CheckCursor(view, Empty, 18);
        // The rest of a name that is changed
        Write("Board.Clear();");
        for (var i = 0; i < 6; i++)
            Ed.Press(Key.Left);
        Ed.Press(Key.Backspace);
        Ed.Type("o");
        Is(Ed.ChosenName(), "Count", "the first name for Co");
        Ed.Press(Key.Tab);
        CheckLine("Board.Count();", "the rest of the name that stood there");
        // Not that of the next one
        Write("x");
        Ed.Press(Key.Left);
        Ed.Type("Boar");
        Ed.Press(Key.Tab);
        CheckLine("Boardx", "a name in front of another one");
    }

    void Habit()
    {
        Write("Board.P");
        Ed.Press(Key.Tab);
        Ed.Type("(");
        CheckLine("Board.Put(", "a ( behind the one that came with the name");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "the call behind it");
        Ed.Type("(");
        CheckLine("Board.Put((", "another (");
        Write("Board.Cl");
        Ed.Press(Key.Tab);
        Ed.Type("();");
        CheckLine("Board.Clear();", "() behind those that came with the name");
        Write("Board.Draw(new Figure { K");
        Ed.Press(Key.Tab);
        Ed.Type(" = A");
        CheckLine("Board.Draw(new Figure { Kind = A", "= with its spaces");
        Write("Board.Draw(new Figure { K");
        Ed.Press(Key.Tab);
        Ed.Type("=A");
        CheckLine("Board.Draw(new Figure { Kind = A", "= without a space in front");
        // Only directly behind it
        Write("Board.P");
        Ed.Press(Key.Tab);
        Ed.Type("1");
        Ed.Press(Key.Backspace);
        Ed.Type("(");
        CheckLine("Board.Put((", "a ( after something else");
        Write("Board.P");
        Ed.Press(Key.Tab);
        Ed.Press(Key.Left);
        Ed.Press(Key.Right);
        Ed.Type("(");
        CheckLine("Board.Put((", "a ( after moving away and back");
    }

    void Between()
    {
        Write("Board.Put(");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "behind the (");
        Ed.Type("Animal.Bat");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "in the first argument");
        Ed.Type(", ");
        Is(Ed.Call(), "Put(Animal kind, [Dot at], float size = 1)", "behind the first comma");
        Ed.Type("Dot.Middle, Board.Count(1, ");
        Is(Ed.Call(), "Count(int from, [int to])", "in a call within the call");
        Ed.Type("2)");
        Is(Ed.Call(), "Put(Animal kind, Dot at, [float size = 1])", "behind the ) of the call within");
        Ed.Type(" * [1, 2, (3 + ");
        Is(Ed.Call(), "Put(Animal kind, Dot at, [float size = 1])", "in brackets of other kinds");
        Ed.Type("1)], ");
        Is(Ed.Call(), "Put(Animal kind, Dot at, float size = 1)", "behind the last argument");
        Write("Board.Put(at: ");
        Is(Ed.Call(), "Put(Animal kind, [Dot at], float size = 1)", "behind at:");
        Ed.Type("Dot.Middle, kind: ");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "behind kind:");
        Ed.Type("Animal.Bat)");
        Is(Ed.Call(), "", "behind the )");
        Ed.Press(Key.Backspace);
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "with the ) taken away");
        Write("Board.Put(Animal.Bat, new Dot(\"(,\".ByteCount(), ");
        Is(Ed.Call(), "new Dot(float X, [float Y])", "behind a text with a ( and a comma");
    }

    void Moving()
    {
        Write("Board.Put(Animal.Bat, Dot.Middle, Board.Count(1, 2));");
        Is(Ed.Call(), "", "behind the call");
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Left);
        Is(Ed.Call(), "", "moved into it");
        Ed.Type("3");
        Is(Ed.Call(), "Count(int from, [int to])", "typed there");
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Left);
        Is(Ed.Call(), "Count([int from], int to)", "moved to the argument before");
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Left);
        Is(Ed.Call(), "Put(Animal kind, Dot at, [float size = 1])", "moved out of the call within");
        Ed.Press(Key.End);
        Is(Ed.Call(), "", "moved behind all");
        Ed.Press(Key.Left);
        Ed.Press(Key.Left);
        Is(Ed.Call(), "", "moved back into it");
        Ed.Ctrl(Key.I);
        Is(Ed.Call(), "Put(Animal kind, Dot at, [float size = 1])", "Ctrl+I in it");
        Ed.Press(Key.Up);
        Ed.Press(Key.Escape);
        Ed.Press(Key.Up);
        Is(Ed.Call(), "", "on another line");
        Write("Board.Put(");
        Ed.Ctrl(Key.F);
        Is(Ed.Call(), "", "in the bar that finds");
        Ed.Press(Key.Escape);
        Is(Ed.Call(), "", "after the bar that finds");
        Write("Board.Put(");
        Ed.Blur();
        Is(Ed.Call(), "", "without the focus");
        Ed.Focus(view);
    }

    void Closing()
    {
        Write("Board.Put(");
        Test.Check(Ed.Names() != "" && Ed.Modal(), "the list does not take Escape");
        Ed.Press(Key.Escape);
        Test.Check(Ed.Names() == "" && Ed.Call() != "" && Ed.Modal(), $"Escape closed '{Ed.Names()}', '{Ed.Call()}'");
        Ed.Press(Key.Escape);
        Test.Check(Ed.Call() == "" && !Ed.Modal(), $"Escape did not close '{Ed.Call()}'");
        Ed.Type("Animal.Bat, ");
        Is(Ed.Call(), "", "typed on after Escape");
        Test.Check(Ed.Names() != "", "no list after Escape on the call");
        var asked = Ed.Asked();
        for (var i = 0; i < 3; i++)
            Ed.Press(Key.Left);
        Ed.Press(Key.End);
        Test.Check(Ed.Call() == "" && Ed.Asked() == asked, $"moved in a closed call: '{Ed.Call()}', tcs was asked {Ed.Asked() - asked} times");
        Ed.Type("new Dot(");
        Is(Ed.Call(), "new Dot([float X], float Y)", "another call after Escape");
        Ed.Press(Key.Escape);
        Ed.Ctrl(Key.I);
        Is(Ed.Call(), "new Dot([float X], float Y)", "Ctrl+I after Escape");
    }

    void Listing()
    {
        Write("Board.Put(");
        Is(Ed.Names(), "Animal.Bird Animal.Bat", "for an enum");
        Is(Ed.ChosenName(), "", "the chosen one while nothing is typed");
        Ed.Press(Key.Down);
        Is(Ed.ChosenName(), "Animal.Bird", "down");
        Ed.Press(Key.Enter);
        CheckLine("Board.Put(Animal.Bird", "Enter on a chosen one");
        Ed.Type(",");
        Is(Ed.Names(), "Dot.Middle new Dot", "for a record struct");
        Ed.Type(" ");
        Is(Ed.Names(), "Dot.Middle new Dot", "with a space");
        Ed.Press(Key.Up);
        Is(Ed.ChosenName(), "new Dot", "up");
        Ed.Press(Key.Down);
        Is(Ed.ChosenName(), "Dot.Middle", "down from the last");
        Ed.Press(Key.Tab);
        CheckLine("Board.Put(Animal.Bird, Dot.Middle", "Tab on a chosen one");
        Ed.Type(", ");
        Is(Ed.Names(), "", "for a number");
        Ed.Type("c");
        Is(Ed.ChosenName(), "count", "the first name for c where a number is wanted");
        Write("Board.Put(");
        Ed.Press(Key.Tab);
        CheckLine("Board.Put(Animal.Bird", "Tab while none is chosen");
        Write("Board.Put(b");
        Test.Check(Ed.Names().StartsWith("Board Animal.Bird Animal.Bat "), $"for b: {Ed.Names()}");
        Ed.Press(Key.Backspace);
        Is(Ed.Names(), "Animal.Bird Animal.Bat", "with the b taken away");
        Is(Ed.ChosenName(), "", "the chosen one with the b taken away");
        Write("var figure = new Figure { ");
        Is(Ed.Names(), "At Kind Size", "what a new object can get");
        Ed.Type("Kind = ");
        Is(Ed.Names(), "Animal.Bird Animal.Bat", "for a field that is set");
        Ed.Type("Animal.Bat, ");
        Is(Ed.Names(), "At Size", "what it can still get");
    }

    void Lines()
    {
        Write("Board.Put(");
        Ed.Press(Key.Enter);
        Test.Check(Ed.CursorLine(view) == Empty + 1, $"Enter while none is chosen: '{Ed.Line(view, Empty)}'");
        Is(Ed.Call(), "Put([Animal kind], Dot at, float size = 1)", "on the next line");
        Is(Ed.Names(), "Animal.Bird Animal.Bat", "on the next line");
        Ed.Type("Animal.Bat, // the kind,");
        Ed.Press(Key.Enter);
        Is(Ed.Call(), "Put(Animal kind, [Dot at], float size = 1)", "behind a comment");
        Ed.Type("Dot.Middle);");
        Is(Ed.Call(), "", "behind the ) on another line");
        Ed.Press(Key.Enter);
        Is(Ed.Names(), "", "on the line behind a statement");
        Write("// 名前");
        Ed.Press(Key.Enter);
        Is(Ed.Names(), "", "on the line behind Japanese text");
        Write("Board.Put(Animal.Bat, // 真ん中");
        Ed.Press(Key.Enter);
        Is(Ed.Call(), "Put(Animal kind, [Dot at], float size = 1)", "behind a comment in Japanese");
        Write("Board.Put(\"名前、\", ");
        Is(Ed.Call(), "Put(Animal kind, [Dot at], float size = 1)", "behind a text in Japanese");
    }

    // How often tcs is asked, for each piece of text that is typed
    void Asking()
    {
        Write("");
        List<(string Text, int Times)> texts = [
            ("Board", 1), (".", 1), ("Count", 0), ("(", 1), ("12", 0), (",", 1), (" 3", 0), (" + 4", 0), (")", 0), (";", 0),
            (" Board", 1), (".", 1), ("Put", 0), ("(", 1), ("Animal", 0), (".", 1), ("Bat", 0), (",", 1), (" ", 0), ("Dot", 0), (".", 1), ("Middle", 0), (", ", 1), ("1);", 0),
            (" /* Board */", 0), (" Board", 1), (" // Board, Animal. (a, b", 0),
        ];
        foreach (var (text, times) in texts)
        {
            var before = Ed.Asked();
            Ed.Type(text);
            Test.Check(Ed.Asked() - before == times, $"tcs was asked {Ed.Asked() - before} times for '{text}' in '{Ed.Line(view, Empty)}', want {times}");
        }
    }

    void Nowhere()
    {
        List<string> texts = ["if (", "count = (", "// Board.Put(", "\"Board.Put(", "Board.Nothing(", "Board.Clear(); (", "Board.Put(Animal.Bat); count = count, "];
        foreach (var text in texts)
        {
            Write(text);
            Is(Ed.Call(), "", $"in {text}");
        }
        Write("Board.Put(");
        Ed.Shift(Key.Left);
        Is(Ed.Call(), "", "with something selected");
        view = Ed.Open(Ed.Write("Loose.cs", "class Loose\n{\n}\n"));
        Ed.SetCursor(view, 2, 2);
        Ed.Type(" Loose(");
        Is(Ed.Call(), "", "in a file of no game");
        view = Ed.Open("game/Game.cs");
    }

    void Placed()
    {
        Write("Board.Put(");
        Ed.ScrollToTop(view, Empty - 8);
        var name = Ed.Command(view, "Put", -1);
        Test.Check(name >= 0 && Ed.CmdY(name) == Ed.LineY(view, Empty - 1) && Ed.CmdX(name) == Ed.ColX(view, Empty, 15), "the call is not above the one in the text");
        var kind = Ed.Command(view, "Animal kind", -1);
        var at = Ed.Command(view, "Dot at", -1);
        Test.Check(kind >= 0 && at >= 0 && Ed.CmdColor(kind) == Style.Accent && Ed.CmdColor(at) != Style.Accent, "the first parameter does not stand out");
        Test.Check(Ed.CmdY(Ed.Command(view, "Animal.Bird", -1)) == Ed.LineY(view, Empty + 1), "the list is not below the line");
        Test.Check(Ed.Command(view, "at is its middle, in meters.", -1) < 0, "what is said of another parameter is drawn");
        Ed.Type("Animal.Bat, ");
        Test.Check(Ed.CmdY(Ed.Command(view, "at is its middle, in meters.", -1)) == Ed.LineY(view, Empty - 1), "what is said of the parameter is not above the line");
        Test.Check(Ed.Command(view, "The size tells how wide it is.", -1) < 0 && Ed.Command(view, "Puts something on the board.", -1) < 0, "what is said of others is drawn");
        Test.Check(Ed.CmdColor(Ed.Command(view, "Dot at", -1)) == Style.Accent, "the second parameter does not stand out");
        // At the top of the view there is no room above the line
        Ed.ScrollToTop(view, Empty);
        name = Ed.Command(view, "Put", -1);
        Test.Check(name >= 0 && Ed.CmdY(name) == Ed.LineY(view, Empty + 1), "at the top of the view the call is not below the line");
        Test.Check(Ed.CmdY(Ed.Command(view, "Dot.Middle", -1)) == Ed.LineY(view, Empty + 3), "the list is not below the call");
        // At the bottom of it the list is above the line
        Ed.ScrollToTop(view, 1);
        Test.Check(Ed.CmdY(Ed.Command(view, "Put", -1)) == Ed.LineY(view, Empty - 2), "at the bottom of the view the call is not above the line");
    }

    // Whatever the height of the view: nothing covers the line, and the call and the list do not cover each other
    void Low()
    {
        for (var h = 420; h >= 40; h -= 20)
        {
            Write("Board.Put(Animal.Bat, ");
            _ = Ed.Draw(view, Ed.ViewW, h);
            var line = Ed.LineY(view, Empty);
            HashSet<float> rows = [];
            var n = Ed.Draw(view, Ed.ViewW, h);
            var name = Ed.Command(view, "Put", -1, Ed.ViewW, h);
            var top = name < 0 ? -1 : Ed.CmdY(name);
            for (var i = 0; i < n; i++)
            {
                if (Ed.CmdLine(i) != -1 || Ed.CmdKind(i) != DrawKind.Text)
                    continue;
                var y = Ed.CmdY(i);
                Test.Check(y + Ed.LineH <= line || y >= line + Ed.LineH, $"'{Ed.CmdText(i)}' is at {y} in a view of {h}, the line at {line}");
                var isOfCall = name >= 0 && (y == top || y == top + Ed.LineH);
                Test.Check(!isOfCall || !Ed.CmdText(i).StartsWith("new Dot") && !Ed.CmdText(i).StartsWith("Dot."), $"'{Ed.CmdText(i)}' of the list is at {y} in a view of {h}, the call at {top}");
            }
        }
        Ed.ScrollToTop(view, 1);
        _ = Ed.Draw(view);
    }

    void ByMouse()
    {
        Write("Board.Put(");
        Ed.ScrollToTop(view, Empty - 8);
        var name = Ed.Command(view, "Put", -1);
        Ed.Click(view, Ed.CmdX(name) + 3, Ed.CmdY(name) + 3);
        Ed.CheckCursor(view, Empty, 19);
        Test.Check(Ed.Call() != "", "a press on the call closed it");
        var row = Ed.Command(view, "Animal.Bat", -1);
        Ed.Click(view, Ed.CmdX(row) + 3, Ed.CmdY(row) + 3);
        CheckLine("Board.Put(Animal.Bat", "a press on a name");
        Ed.Click(view, Ed.TextX(view) + 2, Ed.LineY(view, Empty - 3) + 2);
        Is(Ed.Call(), "", "after a press beside it");
    }
}
