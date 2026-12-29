// The first value of a field is pulled with the mouse.
//   - The object that is there gets the value too, without starting the game over: during the pull, after it, with Esc and with undo. A static does as well
//   - Of a vector only the part that is pulled is written, and the game goes on with the others
//   - A value that the game itself writes in every frame begins each frame of the pull with the pulled one
//   - Nobody is told that running objects do not take the value, for they have it. With two objects and none chosen they do not, and that is told until Esc
//   - A first value that is typed and saved is told as ever
using Lub;
using LiderCore;

class TestDragField : IGame
{
    LiderTest lider = new LiderTest { };
    const string Mover = "game(Game).Mover";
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

    string Now(string path, string name) => LiderTest.TextIn(lider.Values(path), name);
    float Number(string path, string name) => Now(path, name).ToFloatOrNull() ?? -1;

    void Is(string got, string want, string what) => Test.Check(got == want, $"stage {stage}: {what} is '{got}', want '{want}'");

    void Told(string? start)
    {
        var told = lider.NoticesOf(lider.FocusWindow());
        Test.Check(start is { } want ? told.Count == 1 && told[0].StartsWith(want) : told.Count == 0, $"stage {stage}: the window tells '{told.Join(", ")}', want '{start ?? ""}'");
    }

    // What is open may lie over the number
    void Open(string line, string number)
    {
        if (lider.Opened() != null)
            lider.Press(Key.Escape);
        lider.ClickText(line, number);
    }

    void Pull(string line, string number, float steps)
    {
        lider.PressSpot(SpotKind.Scale);
        lider.DragSteps(steps);
        Test.Check(lider.FocusFile().Lines().Any(one => one.Contains(line) && one.Contains(number)), $"stage {stage}: the line of {line} has no {number}");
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
                lider.FocusGame();
                break;
            case 1:
                isDone = waited > 60;
                if (isDone)
                    Open("Speed", "1.5f");
                break;
            case 2:
                Pull("Speed", "1.7f", 2);
                break;
            case 3:
                Is(Now(Mover, "Speed"), "1.7", "the speed during the pull");
                Told(null);
                lider.LetGo();
                break;
            case 4:
                Is(Now(Mover, "Speed"), "1.7", "the speed after the pull");
                Told(null);
                lider.Press(Key.Z, KeyMods.Ctrl);
                break;
            case 5:
                Is(Now(Mover, "Speed"), "1.5", "the speed after undo");
                Told(null);
                Pull("Speed", "9.5f", 80);
                break;
            case 6:
                Is(Now(Mover, "Speed"), "9.5", "the speed during the pull");
                lider.Press(Key.Escape);
                lider.LetGo();
                break;
            case 7:
                Is(Now(Mover, "Speed"), "1.5", "the speed after Esc");
                Told(null);
                Open("At", "0.5f");
                break;
            case 8:
                Test.Check(lider.Opened() is { } at && at.Name == "At.y", $"opened '{(lider.Opened() is { } it ? it.Name : "")}', want At.y");
                Pull("At", "0.9f", 4);
                break;
            case 9:
                Is(Now($"{Mover}.At", "Y"), "0.9", "the height during the pull");
                Test.Check(Number($"{Mover}.At", "X") > 60, $"the mover went back to {Now($"{Mover}.At", "X")}");
                Told(null);
                lider.LetGo();
                Open("Fuel", "100");
                break;
            case 10:
                Pull("Fuel", "120", 20);
                break;
            case 11:
                isDone = waited == 5;
                // It has burned one since the frame began
                Is(Now(Mover, "Fuel"), "119", "the fuel during the pull");
                if (isDone)
                    lider.LetGo();
                break;
            case 12:
                Is(Now(Mover, "Fuel"), "119", "the fuel in the frame after the pull");
                Open("Best", "7");
                break;
            case 13:
                Is(Now(Mover, "Fuel"), "118", "the fuel when it burns again");
                Pull("Best", "8", 1);
                break;
            case 14:
                Is(Now("Mover", "Best"), "8", "the static during the pull");
                Told(null);
                lider.LetGo();
                break;
            case 15:
                Is(Now("Mover", "Best"), "8", "the static after the pull");
                Told(null);
                Open("Hp", "10");
                break;
            case 16:
                Pull("Hp", "11", 1);
                break;
            case 17:
                Is($"{Now("game(Game).Twins[0]", "Hp")} {Now("game(Game).Twins[1]", "Hp")}", "10 10", "the two of whom none is chosen");
                Told("14: Twin.Hp ");
                lider.Press(Key.Escape);
                lider.LetGo();
                break;
            case 18:
                Told(null);
                Pull("Hp", "12", 2);
                break;
            case 19:
                lider.LetGo();
                break;
            case 20:
                Told("14: Twin.Hp ");
                Test.Check(lider.Restarts() == 0, $"the game started over {lider.Restarts()} times");
                lider.FocusCode();
                Ed.Retype(lider.FocusFile(), "Speed", "1.5f", "3");
                Ed.SaveFile(lider.FocusFile());
                break;
            case 21:
                isDone = w.InitChanged.Contains("Mover.Speed");
                if (isDone)
                    Is(Now(Mover, "Speed"), "1.5", "the speed when another is typed");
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
}
