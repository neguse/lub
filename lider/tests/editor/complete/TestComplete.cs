// The list of the names that can stand where the user types. The names come from the tcs in lub, so the test has a game of its own (game/).
//   - A `.` lists what is behind it, and a letter lists what can stand there and begins with it
//   - What is typed picks from the list: first the names that begin with it, then those in which it begins the words
//   - Taking away a letter of a name, or the point or the ( behind it, lists what fits the rest: also of a name that stands there already
//   - Up and down choose, going around at the ends. Enter and Tab put the name in the place of what is typed
//   - Enter breaks the line where nothing is missing from the name, and behind a word of the language
//   - Escape closes the list for this name, until all that is typed of it is taken away. It is closed too when the cursor leaves the name, and when something else takes the keys.
//     When a name has been put in, it comes back with the next letter
//   - No list in a comment, a text or a number, with two cursors, or outside of a game, and none while kana are converted
//   - What the open files have in the editor counts, saved or not. The file where one types is always the one that one sees
//   - The list is drawn in front, below the line, and above it at the bottom of the view. In a low view it has fewer rows
//   - A press on a name puts it in. The wheel goes through the list, also in small parts of a step, and the chosen name goes with it
using Lub;
using LiderCore;
using LiderEditor;

class TestComplete : IGame
{
    // The empty line of Game.cs
    const int Empty = 18;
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
        Behind();
        Picking();
        Choosing();
        Ending();
        Closing();
        Erasing();
        Nowhere();
        WithKana();
        Unsaved();
        Asked();
        Placed();
        Low();
        ByMouse();
        Words();
        Test.Pass();
    }

    // Types text into the empty line, behind 8 spaces
    void Write(string text)
    {
        Clear();
        Ed.Insert(view, "        ");
        Ed.Type(text);
    }

    void Clear()
    {
        Ed.Select(view, Empty, 1, Empty, 1000);
        Ed.Insert(view, "");
        Test.Check(Ed.Line(view, Empty) == "" && Ed.Names() == "", $"left on the line: '{Ed.Line(view, Empty)}', list: {Ed.Names()}");
    }

    // The row of the list with this name, from 0 (-1 if there is none)
    static int RowOf(string name) => Ed.Names().SplitBy(" ").IndexOrNull(one => one == name) ?? -1;

    void CheckLine(string text, string what) => Test.Check(Ed.Line(view, Empty) == $"        {text}", $"{what}: '{Ed.Line(view, Empty)}', want '        {text}'");
    void CheckNames(string names, string what) => Test.Check(Ed.Names() == names, $"{what}: the list is '{Ed.Names()}', want '{names}'");

    void Behind()
    {
        Write("bird.");
        CheckNames("Speed Size Height Flap", "behind a point");
        Test.Check(Ed.ChosenName() == "Speed", $"chosen at first: {Ed.ChosenName()}");
        Write("Bird.");
        CheckNames("Hatch", "behind the point of a type");
        Write("bird.F");
        CheckNames("Flap", "with a letter behind the point");
        Ed.Press(Key.Backspace);
        CheckNames("Speed Size Height Flap", "with the letter taken away again");
        Ed.Press(Key.Backspace);
        CheckNames("bird Bird", "with the point taken away");
        Write("nothing.");
        CheckNames("", "behind what is not there");
        Test.Check(Ed.Command(view, "there is no nothing here") >= 0, "it does not say why there are no names");
        Write("elseCount = bird.Height > 1 ? 1 : 2;");
        CheckNames("", "behind a finished statement");
    }

    void Picking()
    {
        Write("g");
        Test.Check(Ed.Names().StartsWith("gravity "), $"g: {Ed.Names()}");
        Ed.Type("r");
        CheckNames("gravity Grid", "gr");
        // A capital asks for one
        Write("G");
        Test.Check(RowOf("Game") == 0 && RowOf("Grid") > 0 && RowOf("gravity") > RowOf("Grid"), $"G: {Ed.Names()}");
        // The beginnings of the words in a name
        Write("eCo");
        CheckNames("elseCount", "eCo");
        Write("lseCount");
        CheckNames("", "a piece from the middle of a word");
        // A whole name is the best even if others that begin with it are nearer
        Write("Vec2");
        Test.Check(Ed.ChosenName() == "Vec2", $"Vec2: {Ed.Names()}");
    }

    void Choosing()
    {
        Write("bird.");
        Ed.Press(Key.Down);
        Test.Check(Ed.ChosenName() == "Size", $"down: {Ed.ChosenName()}");
        Ed.Press(Key.Up);
        Ed.Press(Key.Up);
        Test.Check(Ed.ChosenName() == "Flap", $"up from the first: {Ed.ChosenName()}");
        Ed.Press(Key.Down);
        Test.Check(Ed.ChosenName() == "Speed", $"down from the last: {Ed.ChosenName()}");
        Ed.CheckCursor(view, Empty, 14);
        Ed.Press(Key.Down);
        Ed.Press(Key.Enter);
        CheckLine("bird.Size", "Enter");
        CheckNames("", "after Enter");
        Ed.CheckCursor(view, Empty, 18);
        // What is typed is replaced, also in another case, and what stands behind the cursor stays
        Write("BIRD");
        Ed.Press(Key.Tab);
        CheckLine("bird", "in another case");
        Ed.Press(Key.Tab);
        Test.Check(Ed.Line(view, Empty) == "        bird    ", $"Tab without a list: '{Ed.Line(view, Empty)}'");
        Write("bird.sp;");
        Ed.Press(Key.Left);
        Ed.Type("e");
        Ed.Press(Key.Tab);
        CheckLine("bird.Speed;", "Tab");
        Ed.CheckCursor(view, Empty, 19);
        // The next one is asked for anew
        Write("bi");
        Ed.Press(Key.Enter);
        Ed.Type(".si");
        CheckNames("Size", "behind a name that was put in");
        Ed.Press(Key.Enter);
        CheckLine("bird.Size", "two names");
        // Undo takes the name back in one step
        Ed.Ctrl(Key.Z);
        Test.Check(!Ed.Line(view, Empty).Contains("Size"), $"undone: '{Ed.Line(view, Empty)}'");
    }

    // Where a line often ends without a `;`
    void Ending()
    {
        Write("bird.Speed");
        CheckNames("Speed", "a whole name");
        Ed.Press(Key.Tab);
        CheckLine("bird.Speed", "Tab behind a whole name");
        CheckNames("", "after Tab behind a whole name");
        Write("bird.Speed");
        Ed.Press(Key.Enter);
        Test.Check(Ed.CursorLine(view) == Empty + 1 && Ed.Line(view, Empty) == "        bird.Speed", $"Enter behind a whole name: '{Ed.Line(view, Empty)}'");
        Ed.Ctrl(Key.Z);
        Write("else");
        CheckNames("", "a word of the language");
        Ed.Type("C");
        CheckNames("elseCount", "a name that begins with one");
    }

    void Closing()
    {
        Write("bird.");
        Ed.Press(Key.Escape);
        CheckNames("", "Escape");
        Ed.Type("S");
        CheckNames("", "typed on after Escape");
        Ed.Type(";b");
        Test.Check(Ed.Names() != "", "the next name has no list after Escape");
        // A name begins anew when all that is typed of it is taken away
        Write("bird.S");
        Ed.Press(Key.Escape);
        Ed.Press(Key.Backspace);
        CheckNames("", "with everything taken away after Escape");
        Ed.Type("S");
        CheckNames("Speed Size", "begun anew after Escape");
        Ed.Press(Key.Enter);
        CheckLine("bird.Speed", "begun anew after Escape");
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Backspace);
        CheckNames("Speed Size", "with a part taken away of a name that was put in");
        Ed.Type("i");
        CheckNames("Size", "typed on from the rest of a name that was put in");
        Ed.Press(Key.Enter);
        for (var i = 0; i < 4; i++)
            Ed.Press(Key.Backspace);
        CheckNames("Speed Size Height Flap", "with a name taken away that was put in");
        Ed.Type("H");
        CheckNames("Height", "in the place of a name that was put in");
        Write("bird.S");
        Ed.Press(Key.Left);
        CheckNames("Speed Size Height Flap", "back at the point");
        Ed.Press(Key.Left);
        CheckNames("", "in front of the point");
        Write("bird.S");
        Ed.Press(Key.Right);
        CheckNames("", "on the next line");
        Write("bird.S");
        Ed.Shift(Key.Left);
        CheckNames("", "with something selected");
        Write("bird.S");
        Ed.Ctrl(Key.F);
        CheckNames("", "in the bar that finds");
        Ed.Press(Key.Escape);
        CheckNames("", "after the bar that finds");
        Write("bird.S");
        Ed.Blur();
        CheckNames("", "without the focus");
        Ed.Focus(view);
    }

    // In a name that nobody types now
    void Erasing()
    {
        Write("bird.Speed = 1;");
        for (var i = 0; i < 5; i++)
        {
            Ed.Press(Key.Backspace);
            CheckNames("", $"with {i + 1} taken away behind a name");
        }
        Ed.Press(Key.Backspace);
        CheckNames("Speed", "with a letter taken away");
        Ed.Ctrl(Key.Backspace);
        CheckNames("Speed Size Height Flap", "with a word taken away");
        Ed.Ctrl(Key.Backspace);
        CheckNames("", "with all taken away");
        Write("bird.Speed");
        Ed.Press(Key.Escape);
        Ed.Shift(Key.Left);
        Ed.Press(Key.Delete);
        CheckNames("Speed", "with a selected letter taken away");
        Write("bird.Flap(");
        Ed.Press(Key.Backspace);
        CheckNames("Flap", "with the ( taken away");
        List<string> texts = ["1.55", "// bird", "\"bird", "bird + ", "x = 12", "[bird]", "// 鳥"];
        foreach (var text in texts)
        {
            Write(text);
            Ed.Press(Key.Backspace);
            CheckNames("", $"with a letter of {text} taken away");
        }
    }

    void Nowhere()
    {
        List<string> texts = ["// bird.", "// b", "\"b", "\"bird.", "12", "1.", "0x1f", "var b", "float s", "[.."];
        foreach (var text in texts)
        {
            Write(text);
            CheckNames("", text);
        }
        // A hole of a text is code
        Write("var s = $\"{b");
        Test.Check(Ed.Names().StartsWith("bird"), $"in a hole: {Ed.Names()}");
        Write("b");
        Ed.Mods(true, true);
        Ed.Press(Key.Up);
        Ed.Mods(false, false);
        CheckNames("", "with two cursors");
        Ed.Type("i");
        CheckNames("", "typed with two cursors");
        Ed.Press(Key.Escape);
        Ed.Ctrl(Key.Z);
        Ed.Ctrl(Key.Z);
        view = Ed.Open(Ed.Write("Loose.cs", "class Loose\n{\n}\n"));
        Ed.SetCursor(view, 2, 2);
        Ed.Type(" L");
        CheckNames("", "in a file of no game");
        view = Ed.Open("game/Game.cs");
    }

    // The keys that go through the list go through the candidates of the conversion then, and what it puts into the text begins no name
    void WithKana()
    {
        if (Io.Stat("dict/mozc.dict").Kind == IoKind.Missing)
        {
            Console.WriteLine("SKIP no dictionary for the kana");
            return;
        }
        Write("bird.");
        Ed.Ctrl(Key.Space);
        CheckNames("Speed Size Height Flap", "with the kana mode on");
        Ed.Type("ka");
        CheckNames("", "while kana are converted");
        Ed.Press(Key.Down);
        Ed.Press(Key.Enter);
        Test.Check(!Ed.ImeComposing() && !Ed.Line(view, Empty).Contains("Size"), $"converted behind a point: '{Ed.Line(view, Empty)}'");
        CheckNames("", "when they are in the text");
        Ed.Ctrl(Key.Space);
        Write("b");
        Test.Check(Ed.Names().StartsWith("bird"), $"with the kana mode off again: {Ed.Names()}");
    }

    void Unsaved()
    {
        var bird = Ed.Open("game/Bird.cs");
        Ed.SetCursor(bird, 3, 2);
        Ed.Insert(bird, " public int 数 = 1; public int Wings = 2;\n");
        Ed.Focus(view);
        // The columns of tcs count characters, and those of the editor bytes
        Write("var x = \"鳥が飛ぶ\"; bird.W");
        CheckNames("Wings", "declared in a file that is not saved");
        Ed.Press(Key.Enter);
        CheckLine("var x = \"鳥が飛ぶ\"; bird.Wings", "behind other letters");
        Ed.Focus(bird);
        Ed.Ctrl(Key.Z);
        Ed.Focus(view);
        Write("bird.W");
        CheckNames("", "when that is undone");
        // Somebody else has just made another one of a file that is saved
        var saved = Ed.Read("game/Bird.cs");
        _ = Ed.Write("game/Bird.cs", "class Bird { }\n");
        Ed.Focus(bird);
        Ed.SetCursor(bird, 10, 40);
        Ed.Ctrl(Key.I);
        Test.Check(Ed.Names().StartsWith("strength "), $"in the text that one sees: {Ed.Names()}");
        _ = Ed.Write("game/Bird.cs", saved);
        Ed.Focus(view);
    }

    // Ctrl+I opens the list where nothing is typed
    void Asked()
    {
        Write("elseCount = ");
        CheckNames("", "nothing typed");
        Ed.Ctrl(Key.I);
        Test.Check(Ed.Names().StartsWith("elseCount "), $"Ctrl+I: {Ed.Names()}");
        Ed.Type("b");
        Ed.Press(Key.Backspace);
        Test.Check(Ed.Names().StartsWith("elseCount "), $"back at nothing typed: {Ed.Names()}");
        Write("bird.S");
        Ed.Press(Key.Escape);
        Ed.Ctrl(Key.I);
        CheckNames("Speed Size", "Ctrl+I after Escape");
    }

    void Placed()
    {
        Write("bird.H");
        Ed.ScrollToTop(view, Empty - 2);
        var row = Ed.Command(view, "Height");
        Test.Check(row >= 0 && Ed.CmdLine(row) == -1, "the name is not drawn in front");
        Test.Check(Ed.CmdY(row) == Ed.LineY(view, Empty + 1) && Ed.CmdX(row) == Ed.ColX(view, Empty, 14), $"the name is at {Ed.CmdX(row)}, {Ed.CmdY(row)}, not below what is typed: {Ed.ColX(view, Empty, 14)}, {Ed.LineY(view, Empty + 1)}");
        Test.Check(Ed.Command(view, "float") >= 0, "its type is not drawn");
        Test.Check(Ed.Command(view, "How far up it is.") >= 0 && Ed.Command(view, "The ground is 0.") >= 0, "what its /// says is not drawn");
        // At the bottom of the view
        Ed.ScrollToTop(view, 2);
        row = Ed.Command(view, "Height");
        Test.Check(row >= 0 && Ed.CmdY(row) == Ed.LineY(view, Empty - 1), $"the name is at {Ed.CmdY(row)}, not above the line {Ed.LineY(view, Empty)}");
        Test.Check(Ed.CmdY(Ed.Command(view, "How far up it is.")) < Ed.LineY(view, Empty - 1), "what its /// says is between the name and the line");
        // Longer than there is room for
        Write("elseCount = ");
        Ed.Ctrl(Key.I);
        for (var i = 0; i < 20; i++)
            Ed.Press(Key.Down);
        Test.Check(Ed.Command(view, Ed.ChosenName()) >= 0, $"{Ed.ChosenName()}, the chosen one, is not drawn");
    }

    // The list stays in a view of any height and does not cover the line, which stays in sight, and the chosen name is seen
    void Low()
    {
        for (var h = 360; h >= 60; h -= 60)
        {
            Write("elseCount = ");
            Ed.Ctrl(Key.I);
            _ = Ed.Draw(view, Ed.ViewW, h);
            var line = Ed.LineY(view, Empty);
            Test.Check(line >= 0 && line + Ed.LineH <= h, $"the line is at {line} in a view of {h}");
            for (var down = 0; down < 10; down++)
            {
                var isSeen = false;
                var n = Ed.Draw(view, Ed.ViewW, h);
                for (var i = 0; i < n; i++)
                {
                    if (Ed.CmdLine(i) != -1 || Ed.CmdKind(i) != DrawKind.Text)
                        continue;
                    var y = Ed.CmdY(i);
                    isSeen = isSeen || Ed.CmdText(i) == Ed.ChosenName();
                    Test.Check(y >= 0 && y + Ed.LineH <= h && (y + Ed.LineH <= line || y >= line + Ed.LineH), $"'{Ed.CmdText(i)}' is at {y} in a view of {h}, the line at {line}");
                }
                Test.Check(isSeen, $"{Ed.ChosenName()}, the chosen one, is not drawn in a view of {h}");
                Ed.Press(Key.Down);
            }
        }
        Ed.ScrollToTop(view, 1);
        _ = Ed.Draw(view);
    }

    void ByMouse()
    {
        Write("bird.");
        var row = Ed.Command(view, "Size");
        var top = Ed.CmdY(row);
        Ed.Click(view, Ed.CmdX(row) + 3, top + 3);
        CheckLine("bird.Size", "a press on a name");
        CheckNames("", "after a press on a name");
        Write("elseCount = ");
        Ed.Ctrl(Key.I);
        row = Ed.Command(view, Ed.ChosenName(), -1);
        var x = Ed.CmdX(row) + 3;
        var y = Ed.CmdY(row) + 3;
        var scrolled = Ed.ScrollY(view);
        var first = Ed.ChosenName();
        Ed.ScrollAt(view, x, y, -2);
        Test.Check(Ed.Command(view, first, -1) < 0 && Ed.ScrollY(view) == scrolled, "the wheel on the list did not go through it");
        Test.Check(Ed.Command(view, Ed.ChosenName(), -1) >= 0, $"{Ed.ChosenName()}, the chosen one, is not drawn after the wheel");
        for (var i = 0; i < 20; i++)
            Ed.ScrollAt(view, x, y, 0.1f);
        Test.Check(Ed.Command(view, first, -1) >= 0 && Ed.Command(view, Ed.ChosenName(), -1) >= 0, "20 tenths of a step did not go as far back as 2 steps");
        Ed.Click(view, Ed.TextX(view) + 2, Ed.LineY(view, 12) + 2);
        CheckNames("", "a press beside the list");
        Ed.CheckCursor(view, 12, 1);
    }

    // Words that begin with the same letter fit in very many ways
    void Words()
    {
        var bird = Ed.Open("game/Bird.cs");
        Ed.SetCursor(bird, 3, 2);
        Ed.Insert(bird, $" public int {Lists.Repeat("Aa", 40).Join("")} = 1;\n");
        Ed.Focus(view);
        Write("bird.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaab");
        CheckNames("", "what fits but for its last letter");
        Ed.Press(Key.Backspace);
        CheckNames(Lists.Repeat("Aa", 40).Join(""), "what fits");
        Ed.Focus(bird);
        Ed.Ctrl(Key.Z);
        Ed.Focus(view);
        Clear();
    }
}
