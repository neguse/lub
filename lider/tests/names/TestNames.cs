// The list of the names that can stand where one types, in the windows of lider (its keys are in tests/editor/complete).
//   - A press on a row of the list puts in its name, and does not reach the text behind it, also not a number there.
//   - Nothing that flies off the text shows on the list
//   - While Backspace is held no new list comes, and tcs is not asked. The list for what is left comes when the key is released
//   - A press on the call that is seen beside its arguments does not reach the text behind it either
//   - The list goes when something else than the code gets the keys. Esc closes only the list
//   - While the list is there, only the line in which one types is drawn again
//   - The game knows nothing of all this until the file is saved
using Lub;
using LiderCore;
using LiderEditor;

class TestNames : IGame
{
    LiderTest lider = new LiderTest { };
    TextureReads reads = new TextureReads { Key = "test_names" };
    int stage = 0;
    int waited = 0;
    int reloads = 0;
    // The empty line of the game, from 0
    const int Empty = 22;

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

    void TestFrame()
    {
        var w = lider.Work();
        var isDone = true;
        switch (stage)
        {
            case 0:
                w.FocusOn(Options.TestFile);
                lider.FocusCode();
                break;
            case 1:
                // The windows come to their places
                isDone = waited > 60;
                break;
            case 2:
                reloads = lider.Reloads();
                File().MoveTo(Empty, 0);
                lider.Type("        radar.");
                Test.Check(Ed.Names() == "Range Sweep", $"behind the point: '{Ed.Names()}'");
                break;
            case 3:
                Test.Check(Ed.Names() != "", "the list has gone while nothing happened");
                lider.Type("S");
                Is(Ed.Names(), "Sweep", "the list for S");
                break;
            case 4:
                var redrawn = lider.Panel(lider.FocusWindow()).RedrawnLines;
                Test.Check(redrawn == 1, $"typing beside the list redrew {redrawn} lines (-1 is all)");
                lider.Press(Key.Backspace);
                break;
            case 5:
                // The list is above the line, and what is left of the S flies up behind it
                if (waited == 12)
                {
                    var list = ListArea();
                    var flying = lider.ReactionOf(lider.FocusWindow()).Removed.Live;
                    // The upper end of a piece, when it is small
                    Test.Check(flying.Any(one => IsIn(list, lider.ViewportPoint(lider.PointAt(one.Angle, one.Y + 0.005f)))), $"none of the {flying.Count} pieces of the S is where the list is");
                    var behind = lider.Seen("test_names_behind");
                    flying.Clear();
                    reads.Ask([behind, lider.Seen("test_names_alone")], list);
                }
                isDone = waited > 12 && reads.Done();
                if (isDone)
                    Test.Check(reads.At(0).InkEnd > 0 && reads.At(0) == reads.At(1), "what is left of the S shows on the list");
                break;
            case 6:
                // The list is above the line, so its last row is in front of the number
                PressAt(lider.TextPx("12345", "12345"));
                Is(File().Text(Empty), "        radar.Sweep(", "the line after a press on the last row");
                Test.Check(lider.Opened() == null && File().Line() == Empty, "the press reached the text behind the list");
                Test.Check(Ed.Names() == "", $"the list is still there: '{Ed.Names()}'");
                Is(Ed.Call(), "Sweep([int angle], int speed)", "the call");
                break;
            case 7:
                // The call is above the line now, in front of the number
                PressAt(lider.TextPx("12345", "12345"));
                Test.Check(lider.Opened() == null && Ed.Call() != "", "the press reached the text behind the call");
                lider.Press(Key.Escape);
                Test.Check(Ed.Call() == "" && !lider.Hidden(), "Esc did not close the call alone");
                PressAt(lider.TextPx("12345", "12345"));
                Test.Check(lider.Opened() != null, "without a list and a call the press does not reach the number");
                lider.Press(Key.Escape);
                break;
            case 8:
                File().MoveTo(Empty, 20);
                lider.Press(Key.Backspace);
                lider.Type(".");
                Test.Check(Ed.Names() == "", $"a method has no members: '{Ed.Names()}'");
                lider.Press(Key.Backspace);
                lider.Type("(si");
                Is(Ed.ChosenName(), "siren", "the first name for si");
                lider.Press(Key.Escape);
                Test.Check(Ed.Names() == "" && Ed.Call() != "" && !lider.Hidden(), "Esc did not close the list alone");
                lider.Press(Key.Backspace);
                lider.Press(Key.Backspace);
                lider.Type("si");
                Is(Ed.ChosenName(), "siren", "the first name for si, typed again");
                lider.Press(Key.P, KeyMods.Ctrl);
                Test.Check(lider.Search().Shown && Ed.Names() == "", $"the list is there while one searches: '{Ed.Names()}'");
                lider.Press(Key.Escape);
                Test.Check(!lider.Search().Shown && Ed.Names() == "", $"the list came back after the search: '{Ed.Names()}'");
                break;
            default:
                Test.Check(lider.Reloads() == reloads && w.Errors.Count == 0, "the game got something of what was typed");
                Test.Pass();
                break;
        }
        if (isDone)
        {
            stage++;
            waited = 0;
        }
    }

    // Px of the list on the display, without its edge: it is drawn a little above what it covers
    PixelRect ListArea()
    {
        var list = File().View.Drawn.Commands.FirstOrNull(command => command.Line == DrawList.InFront && command.Kind == DrawKind.Rect) ?? throw new Exception("there is no list");
        var from = lider.WindowPx(list.X + 3, list.Y + 3);
        var to = lider.WindowPx(list.X + list.W - 3, list.Y + list.H - 3);
        return new PixelRect { X = from.X, Y = from.Y, W = to.X - from.X, H = to.Y - from.Y };
    }

    static bool IsIn(PixelRect area, Vec2 at) => area.Contains(at.X, at.Y);

    void PressAt(Vec2 at)
    {
        lider.MouseMove(at.X, at.Y);
        lider.Click(at.X, at.Y);
    }

    void Is(string got, string want, string what) => Test.Check(got == want, $"stage {stage}: {what} is '{got}', want '{want}'");
}
