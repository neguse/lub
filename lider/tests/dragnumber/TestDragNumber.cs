// A number of the code is pulled with the mouse while the game goes on.
//   - A press at a number while one plays opens its scale beside it, and leaves the keyboard with the game and the cursor where it was
//   - During the pull the game runs with the new number, without a stop, and gets the keys. The file stays as it was until the button goes up
//   - The pull has no end: far beyond the window the same way changes the number by the same. The wheel changes only what a step is worth
//   - When the button goes up, nothing in the file is different but the number. That brings no light and no sound, which a save by the user does
//   - Esc during the pull, undo after it, and a press at the old number bring back the text, the file and the game. Undo and Esc reach the game when there is nothing to give back
//   - A pull that changed nothing leaves nothing behind: what another program saves then reaches the game
//   - What another program saved during the pull is not lost: lider asks. After Esc the file stays, and the game runs it
//   - The button also counts as up when another window gets the focus, and when a key is typed into the text
//   - The mouse is hidden during the pull, and comes out when the button is up or another window has the focus, also when Esc or a key ended the pull before that
//   - While the game is paused, the paused frame is drawn with the new number. Beside the saved version, the draft gets it, and both have it when the button is up
//   - The scale goes along with the text, and closes when one types, moves the cursor, presses elsewhere in lider, searches, or shows another file. Playing on with the mouse does not close it
using Lub;
using LiderCore;

class TestDragNumber : IGame
{
    LiderTest lider = new LiderTest { };
    string source = "";
    int stage = 0;
    int waited = 0;
    // What it was when the last stage began
    int framesBefore = 0;
    int landed = 0;
    Vec2 placeBefore = new Vec2(0, 0);
    Vec2 numberBefore = new Vec2(0, 0);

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

    static string FilePath() => Options.TestFile;
    static string FileText() => Test.FileText(FilePath());
    Document File() => lider.FocusFile();
    string Now(string name) => LiderTest.TextIn(lider.Values(LiderTest.Game), name);
    int Count(string name) => lider.NumberOf(LiderTest.Game, name);

    void Is(string got, string want, string what) => Test.Check(got == want, $"stage {stage}: {what} is '{got}', want '{want}'");

    // The number in the text, in the file, and in the game
    void Speeds(string text, string file, string game)
    {
        Is(File().Text(3), $"    public const float  Speed = {text} ;   // 0.5", "the line");
        Is(FileText(), source.Replace("0.46f", file), "the file");
        Is(Now("Speed"), game, "the number of the game");
    }

    void TestFrame()
    {
        var w = lider.Work();
        var isDone = true;
        switch (stage)
        {
            case 0:
                // Nobody has formatted it
                source = FileText().Replace("float Speed = 0.46f;", "float  Speed = 0.46f ;").Replace("Cells = 40", "Cells=40");
                _ = Io.SaveText(FilePath(), source);
                w.FocusOn(FilePath());
                lider.FocusCode();
                lider.FocusGame();
                break;
            case 1:
                // The windows come to their places, and the game takes the file in
                isDone = waited > 60;
                if (isDone)
                    lider.ClickText("Speed", "0.46f");
                break;
            case 2:
                Test.Check(w.OnGame(), "the press took the keyboard from the game");
                Test.Check(File().Line() == 0 && File().Col() == 0, $"the cursor went to {File().Line()}, {File().Col()}");
                Test.Check(lider.Opened() is { } opened && opened.Name == "Speed" && opened.Dials.Count == 1, "the scale of Speed is not open");
                Test.Check(lider.SpotPx(SpotKind.Scale).Y > lider.TextPx("Speed", "0.46f").Y, "the scale is not below the number");
                Speeds("0.46f", "0.46f", "0.46");
                framesBefore = Count("Frames");
                landed = File().Landed;
                lider.ForgetCue();
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(2);
                lider.KeyDown(Key.W);
                break;
            case 3:
                Speeds("0.48f", "0.46f", "0.48");
                lider.KeyUp(Key.W);
                lider.DragSteps(3);
                break;
            case 4:
                Speeds("0.51f", "0.46f", "0.51");
                Test.Check(!File().Differs(), "the pulled line differs from what the game runs");
                lider.DragSteps(9);
                break;
            case 5:
                Speeds("0.60f", "0.46f", "0.6");
                Test.Check(Count("Frames") == framesBefore + 3 && lider.Restarts() == 0, $"the game ran {Count("Frames") - framesBefore} frames, and started over {lider.Restarts()} times");
                Is($"{Count("Ws")}", "1", "how often W reached the game");
                lider.LetGo();
                Test.Check(!lider.Pulling() && !lider.Hides(), "the button is up, and it is still pulled or the mouse is still hidden");
                break;
            case 6:
                // With as many digits as it had
                Speeds("0.60f", "0.60f", "0.6");
                Quiet();
                Test.Check(w.OnGame() && !File().Dirty(), "the text is not saved, or the game has lost the keyboard");
                lider.Press(Key.Z, KeyMods.Ctrl);
                break;
            case 7:
                Speeds("0.46f", "0.46f", "0.46");
                Quiet();
                lider.Press(Key.Y, KeyMods.Ctrl);
                break;
            case 8:
                Speeds("0.60f", "0.60f", "0.6");
                // The number that was there first
                var before = lider.SpotPx(SpotKind.Before);
                lider.Click(before.X, before.Y);
                break;
            case 9:
                Speeds("0.46f", "0.46f", "0.46");
                Quiet();
                lider.Press(Key.Z, KeyMods.Ctrl);
                lider.Press(Key.Z, KeyMods.Ctrl);
                Is(File().Text(3), "    public const float  Speed = 0.46f ;   // 0.5", "the line after both");
                Is($"{Count("Zs")}", "0", "how often Z reached the game");
                // Nothing is left to give back, so this one is for the game
                lider.Press(Key.Z, KeyMods.Ctrl);
                break;
            case 10:
                Is($"{Count("Zs")}", "1", "how often Z reached the game");
                lider.PressSpot(SpotKind.Scale);
                for (var i = 0; i < 30; i++)
                    lider.DragSteps(100);
                break;
            case 11:
                Speeds("30.46f", "0.46f", "30.46");
                Test.Check(lider.Hides(), "the mouse is not hidden during the pull");
                lider.KeyDown(Key.Escape);
                lider.KeyDown(Key.Escape);
                Test.Check(!lider.Pulling() && lider.Opened() != null, "Esc did not end the pull alone");
                break;
            case 12:
                // The button is still down, and the hand may be anywhere
                lider.DragSteps(100);
                Test.Check(lider.Hides() && !lider.Pulling(), "the mouse came out after Esc, or pulls on");
                Speeds("0.46f", "0.46f", "0.46");
                Quiet();
                lider.LetGo();
                lider.KeyUp(Key.Escape);
                Test.Check(!lider.Hides(), "the mouse did not come out with the button");
                // Only the wheel
                lider.PressSpot(SpotKind.Scale);
                lider.MouseWheel(1);
                lider.LetGo();
                break;
            case 13:
                Speeds("0.46f", "0.46f", "0.46");
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(4);
                break;
            case 14:
                Speeds("0.464f", "0.46f", "0.464");
                lider.DragSteps(6);
                Is(File().Text(3), "    public const float  Speed = 0.470f ;   // 0.5", "the line during the pull");
                lider.LetGo();
                Is(File().Text(3), "    public const float  Speed = 0.47f ;   // 0.5", "the line after it");
                lider.Press(Key.Z, KeyMods.Ctrl);
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(4);
                break;
            case 15:
                Speeds("0.464f", "0.46f", "0.464");
                lider.DragSteps(-4);
                lider.LetGo();
                // Nothing was changed. The game reads its file again, so it gets what somebody else writes there
                _ = Io.SaveText(FilePath(), source.Replace("0.46f", "0.7f"));
                break;
            case 16:
                isDone = Now("Speed") == "0.7" && File().Text(3).Contains("0.7f");
                if (isDone)
                    _ = Io.SaveText(FilePath(), source);
                break;
            case 17:
                isDone = Now("Speed") == "0.46" && File().Text(3).Contains("0.46f");
                Test.Check(!isDone || lider.Opened() == null, "the scale stayed when the text changed");
                if (isDone)
                    lider.ClickText("Cells", "40");
                break;
            case 18:
                Is($"{lider.Opened() is { } cells && cells.Dials[0].IsWhole}", "True", "that Cells is an int");
                lider.PressSpot(SpotKind.Scale);
                lider.MouseWheel(3);
                lider.DragSteps(2.4f);
                break;
            case 19:
                Is(Now("Cells"), "42", "the int of the game");
                lider.LoseFocus();
                Test.Check(!lider.Pulling() && !lider.Hides(), "it is still pulled, or the mouse is hidden, while another window has the focus");
                break;
            case 20:
                Is(FileText(), source.Replace("40", "42"), "the file");
                // What another program saves meanwhile
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(1);
                _ = Io.SaveText(FilePath(), source.Replace("40", "7"));
                break;
            case 21:
                Is(Now("Cells"), "43", "the int of the game");
                lider.LetGo();
                Test.Check(Ed.Modal() && !w.OnGame(), "lider did not ask, or the answer goes to the game");
                Is(FileText(), source.Replace("40", "7"), "the file");
                break;
            case 22:
                Is(Now("Cells"), "7", "the int of the game while lider asks");
                lider.Press(Key.Escape);
                Test.Check(!Ed.Modal(), "Esc did not close the question");
                break;
            case 23:
                Is(FileText(), source.Replace("40", "7"), "the file after no");
                Is(Now("Cells"), "7", "the int of the game after no");
                Is(File().Text(4), "    public const int Cells=43;", "the text after no");
                Test.Check(File().Dirty(), "the text counts as saved");
                _ = Io.SaveText(FilePath(), source.Replace("40", "42"));
                lider.Press(Key.Z, KeyMods.Ctrl);
                Test.Check(!File().Dirty() && !Ed.Modal(), "undo did not go back to what is saved");
                break;
            case 24:
                // The keyboard is at the text now, so a press puts the cursor there too
                lider.ClickText("Cells", "42");
                Test.Check(File().Line() == 4 && lider.Opened() != null, "the press did not put the cursor there, or did not open the scale");
                break;
            case 25:
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(1);
                _ = Io.SaveText(FilePath(), source.Replace("40", "7"));
                // y is an answer to the question, but nobody has read it yet
                lider.Press(Key.Y);
                Test.Check(Ed.Modal() && FileText() == source.Replace("40", "7"), "the key that ended the pull answered the question");
                lider.LetGo();
                lider.Press(Key.Escape);
                _ = Io.SaveText(FilePath(), source.Replace("40", "42"));
                lider.Press(Key.Z, KeyMods.Ctrl);
                Test.Check(!File().Dirty() && !Ed.Modal(), "undo did not go back to what is saved");
                break;
            case 26:
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(1);
                lider.Press(Key.Space);
                Test.Check(!lider.Pulling() && FileText() == source.Replace("40", "43"), "a typed key did not end the pull");
                Test.Check(File().Dirty(), "the key was not typed");
                Test.Check(lider.Hides(), "the mouse came out while the button is down");
                lider.LoseFocus();
                Test.Check(!lider.Hides(), "the mouse is hidden while another window has the focus");
                break;
            case 27:
                Test.Check(lider.Opened() == null, "the scale stayed when somebody typed");
                lider.Press(Key.Z, KeyMods.Ctrl);
                Test.Check(!File().Dirty() && File().Text(4).Contains("43"), "undo did not take back only what was typed");
                lider.Press(Key.Z, KeyMods.Ctrl);
                Test.Check(FileText() == source.Replace("40", "42") && File().Text(4).Contains("42"), "undo at the text did not take the pull back in the file");
                lider.ForgetCue();
                lider.Press(Key.S, KeyMods.Ctrl);
                break;
            case 28:
                Test.Check(lider.LastCue() != "" && lider.ReactionOf(lider.FocusWindow()).Wave > 0, "a save by the user is quiet too");
                source = FileText();
                closed = 0;
                break;
            case 29:
                isDone = Closes();
                break;
            case 30:
                lider.FocusGame();
                lider.ClickText("Cells", "42");
                break;
            case 31:
                placeBefore = lider.SpotPx(SpotKind.Scale);
                numberBefore = lider.TextPx("Cells", "42");
                File().View.ScrollY = File().View.LineHeight();
                break;
            case 32:
                var way = lider.SpotPx(SpotKind.Scale) - placeBefore;
                var numberWay = lider.TextPx("Cells", "42") - numberBefore;
                Test.Check(numberWay.Y < -5 && (way - numberWay).Length() < 0.01f, $"the number was rolled by {numberWay.Y} px and its scale by {way.Y}");
                File().View.ScrollY = File().View.LineHeight() * 6;
                break;
            case 33:
                Test.Check(lider.Opened() != null && lider.Spots().Count == 0, "the scale is still there when its number is rolled out of the window");
                File().View.ScrollY = 0;
                lider.TogglePause();
                break;
            case 34:
                framesBefore = Count("Frames");
                lider.PressSpot(SpotKind.Scale);
                lider.DragSteps(1);
                break;
            case 35:
                Test.Check(lider.FramesBack() == 0 && Count("Frames") == framesBefore, "the pull let the paused game go on");
                Is(Now("Cells"), "43", "the int of the paused game");
                lider.LetGo();
                lider.TogglePause();
                lider.Run("game:compare");
                break;
            case 36:
                isDone = lider.DraftCopies() > 0;
                if (isDone)
                {
                    // The windows of the game have made room for each other
                    lider.PressSpot(SpotKind.Scale);
                    lider.DragSteps(1);
                }
                break;
            case 37:
                Is($"{Now("Cells")} {LiderTest.TextIn(lider.DraftValues(LiderTest.Game), "Cells")}", "43 44", "the int of the saved version and of the draft");
                lider.LetGo();
                break;
            case 38:
                Is($"{Now("Cells")} {LiderTest.TextIn(lider.DraftValues(LiderTest.Game), "Cells")}", "44 44", "the int of both after the pull");
                break;
            default:
                Test.Pass();
                return;
        }
        if (!isDone)
            return;
        stage++;
        waited = 0;
    }

    // The game has taken something in, and nobody was told
    void Quiet()
    {
        var mark = lider.ReactionOf(lider.FocusWindow());
        Test.Check(File().Landed == landed && lider.LastCue() == "" && lider.ParticleCount() == 0 && lider.Landings().Count == 0 && lider.Flash() == 0,
            $"stage {stage}: {File().Landed - landed} landings, the sound '{lider.LastCue()}', {lider.ParticleCount()} particles, {lider.Landings().Count} typed characters, a flash of {lider.Flash()}");
        Test.Check(mark.Wave == 0 && mark.Shake == 0 && mark.Pulse == 0 && mark.Ripple == 0 && mark.LandLabel == 0,
            $"stage {stage}: a wave of {mark.Wave}, a shake of {mark.Shake}, a pulse of {mark.Pulse}, a ripple of {mark.Ripple}, a label of {mark.LandLabel}");
    }

    // What closes the scale of Cells, one after the other: it is opened, looked at, and one of these happens. true after the last one
    int closed = 0;
    bool Closes()
    {
        var w = lider.Work();
        var phase = (waited - 1) % 3;
        if (phase == 0)
        {
            Test.Check(lider.Opened() == null, $"the scale is open before {closed}");
            lider.ClickText("Cells", "42");
        }
        else if (phase == 1)
        {
            switch (closed)
            {
                case 1:
                    // The picture of the game is played on
                    var picture = LiderTest.ContentOf(lider.Backdrop().Windows[0]);
                    lider.Click(picture.X + 5, picture.Y + picture.H * 0.5f);
                    break;
                case 2:
                    lider.PressInCode(Key.Up);
                    break;
                case 3:
                    lider.ClickText("static", "static");
                    break;
                case 4:
                    lider.Run("search:open");
                    break;
                case 5:
                    lider.Press(Key.Escape);
                    break;
                case 6:
                    w.FocusOn(FilePath().Replace("Target.cs", "Game.cs"));
                    break;
                default:
                    return true;
            }
        }
        else
        {
            Test.Check((lider.Opened() != null) == (closed == 0), $"{closed}: the scale is open: {lider.Opened() != null}");
            closed++;
            w.FocusOn(FilePath());
            if (lider.Search().Shown)
                lider.Press(Key.Escape);
            lider.FocusCode();
            if (lider.Opened() != null)
                lider.Press(Key.Escape);
        }
        return false;
    }
}
