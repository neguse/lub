// A color of the code is picked with the mouse while the game goes on.
//   - A press at the square in front of a color opens the picker below it, a second one closes it. Neither the focus nor the cursor moves
//   - The color is the one below the mouse from the press on, and the nearest one when the mouse is beside the picker
//   - A hex color stays one, and `new Color(…)` keeps its form. The object that is there gets the color too, and the game goes on with it
//   - Esc, undo and a press at the old color bring everything back
//   - The picker stays open while the text is written and goes along with its color, until that is no color any more
using Lub;
using LiderCore;

class TestDragColor : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    int waited = 0;

    public void Init()
    {
        lider.Init(1280, 720);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        waited++;
        Test.Check(waited < 600, $"stage {stage} did not come to its end");
        if (!Test.Failed && lider.GameFrames() > 0)
            TestFrame();
        lider.Frame(1.0f / 60);
    }

    Document File() => lider.FocusFile();
    void Is(string got, string want, string what) => Test.Check(got == want, $"stage {stage}: {what} is '{got}', want '{want}'");

    // What stands behind the = of the line, and in the file too if it is saved
    void Reads(string name, string want, bool isSaved)
    {
        var line = lider.FocusFile().Lines().FirstOrNull(line => line.Contains($" {name} = ")) ?? "";
        Is(line, $"{line.SplitBy(" = ")[0]} = {want};", $"the line of {name}");
        Test.Check(Test.FileText(Options.TestFile).Contains(line) == isSaved, $"stage {stage}: the file has '{line}': {!isSaved}");
    }

    // The part of the color, as the game has it
    string Part(string path, string part) => LiderTest.TextIn(lider.Values(path), part);

    void Press(SpotKind kind, float right, float down)
    {
        var at = lider.SpotPx(kind, 0, right, down);
        lider.MouseDown(at.X, at.Y);
    }

    void MoveTo(SpotKind kind, float right, float down)
    {
        var at = lider.SpotPx(kind, 0, right, down);
        lider.MouseMove(at.X, at.Y);
    }

    void TestFrame()
    {
        var w = lider.Work();
        var isDone = true;
        switch (stage)
        {
            case 0:
                w.FocusOn(Options.TestFile);
                lider.FocusCode();
                lider.PressInCode(Key.Down);
                break;
            case 1:
                isDone = waited > 60;
                if (isDone)
                    lider.ClickSquare("Sky");
                break;
            case 2:
                Test.Check(File().Line() == 1 && !w.OnGame(), "the press at the square moved the cursor or the focus");
                Test.Check(lider.Opened() is { } sky && sky.Name == "Sky" && lider.Spots().Count == 3, "the picker of Sky is not open");
                lider.ClickSquare("Sky");
                Test.Check(lider.Opened() == null, "the second press did not close it");
                lider.FocusGame();
                lider.ClickSquare("Sky");
                break;
            case 3:
                Test.Check(w.OnGame(), "the press took the keyboard from the game");
                Press(SpotKind.Square, 0, 0.6f);
                Reads("Sky", "Color.Hex(0x666666)", false);
                // The hue of before, as rich and as bright as it can be
                MoveTo(SpotKind.Square, 1, 0);
                Reads("Sky", "Color.Hex(0x0080FF)", false);
                break;
            case 4:
                Is(Part("game(Game).Sky", "B"), "1", "the blue of the game");
                // Beside the picker
                MoveTo(SpotKind.Square, -3, 9);
                Reads("Sky", "Color.Hex(0x000000)", false);
                MoveTo(SpotKind.Square, 9, -3);
                Reads("Sky", "Color.Hex(0x0080FF)", false);
                lider.LetGo();
                Reads("Sky", "Color.Hex(0x0080FF)", true);
                break;
            case 5:
                Press(SpotKind.Hue, 0.5f, 0);
                Reads("Sky", "Color.Hex(0xFF0000)", false);
                lider.Press(Key.Escape);
                Reads("Sky", "Color.Hex(0x0080FF)", true);
                Test.Check(lider.Opened() != null && !lider.Pulling(), "Esc did not end the pull alone");
                lider.LetGo();
                break;
            case 6:
                Is(Part("game(Game).Sky", "B"), "1", "the blue of the game after Esc");
                Press(SpotKind.Before, 0.5f, 0.5f);
                lider.LetGo();
                Reads("Sky", "Color.Hex(0x336699)", true);
                lider.Press(Key.Z, KeyMods.Ctrl);
                Reads("Sky", "Color.Hex(0x0080FF)", true);
                lider.Press(Key.Z, KeyMods.Ctrl);
                Reads("Sky", "Color.Hex(0x336699)", true);
                lider.Press(Key.Escape);
                lider.ClickSquare("Wing");
                break;
            case 7:
                Is(Part("game(Game).Sky", "B"), "0.6", "the blue of the game after undo");
                Test.Check(lider.Spots().Count == 4, "a color with an alpha has no band for it");
                Press(SpotKind.Alpha, 0.5f, 0.25f);
                Reads("Wing", "new Color(1, 0.5f, 0.25f, 0.75f)", false);
                break;
            case 8:
                Is(Part("game(Game).Bird.Wing", "A"), "0.75", "the alpha of the bird");
                lider.LetGo();
                Press(SpotKind.Hue, 0.5f, 1.0f / 3);
                lider.LetGo();
                Reads("Wing", "new Color(0.25f, 1, 0.25f, 0.75f)", true);
                break;
            case 9:
                Is($"{Part("game(Game).Bird.Wing", "R")} {Part("game(Game).Bird.Wing", "G")}", "0.25 1", "the red and the green of the bird");
                lider.Press(Key.Z, KeyMods.Ctrl);
                lider.Press(Key.Z, KeyMods.Ctrl);
                Reads("Wing", "new Color(1, 0.5f, 0.25f, 0.5f)", true);
                break;
            case 10:
                Is($"{Part("game(Game).Bird.Wing", "R")} {Part("game(Game).Bird.Wing", "A")}", "1 0.5", "the red and the alpha of the bird after undo");
                Test.Check(lider.NoticesOf(lider.FocusWindow()).Count == 0, $"the window tells '{lider.NoticesOf(lider.FocusWindow()).Join(", ")}'");
                // The text is written on, in the lines above it and in front of it
                lider.FocusCode();
                Ed.SetCursor(File().View, 3, 1);
                lider.PressInCode(Key.Enter);
                lider.PressInCode(Key.Down);
                break;
            case 11:
                Follows(8, 0);
                Ed.Retype(File(), "Wing", "public Color", "/* */ public Color");
                break;
            case 12:
                Follows(8, 0);
                Ed.Retype(File(), "Wing", "Wing", "Tip = new Color(0, 0, 1), Wing");
                break;
            case 13:
                Follows(8, 1);
                // It is another color now, but still one
                Ed.Retype(File(), "Wing", "0.25f", "0.75f");
                break;
            case 14:
                Follows(8, 1);
                Test.Check(lider.Opened() is { } wing && wing.Picked is { } color && color.Now.B == 0.75f, "the picker did not take the typed color");
                Ed.Retype(File(), "Wing", "0.75f", "");
                break;
            default:
                Test.Check(lider.Opened() == null, "the picker stayed at what is no color");
                Test.Pass();
                return;
        }
        if (!isDone)
            return;
        stage++;
        waited = 0;
    }

    // The picker is open below color nth of the line
    void Follows(int line, int nth)
    {
        Test.Check(lider.Opened() is { } open && open.Place == new ValuePlace(line, nth, true),
            $"stage {stage}: the picker is at '{(lider.Opened() is { } it ? $"{it.Place}" : "")}', want color {nth} of line {line}");
        Test.Check(lider.Spots().Count > 0 && lider.SpotPx(SpotKind.Square).Y > lider.SquarePx("Wing", nth).Y, $"stage {stage}: the picker is not below its square");
    }
}
