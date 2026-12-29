// The arrows of a vector and the rings of a rotation are pulled with the mouse.
//   - A press at any number of a vector shows an arrow for each of them in the middle of a small picture, and their scales beside it. An arrow changes its number only
//   - The same way changes it by the same, also far beyond the window. After the button went up, the arrow is still where it was pressed, so the hand goes on
//   - The wheel over the picture changes nothing in the text, but what a pull is worth for all of its numbers
//   - A quaternion has three rings. The four numbers of the text and the running object turn alike, whether the hand goes straight on or around
//   - An angle has one ring and its scale, and turns by a radian for each length of the radius
//   - What the numbers were stands beside them, and a press there brings them back
//   - A vector in which something is worked out has only the scale of the number that was pressed
//   - All of it lies below the number, or above it at the lower end of the display, and never leaves the display
using Lub;
using LiderCore;

class TestDragHandles : IGame
{
    LiderTest lider = new LiderTest { };
    const string Boat = "game(Game).Boat";
    int stage = 0;
    int waited = 0;
    // Where the button went down last, and a number of the text then
    Vec2 pressed = new Vec2(0, 0);
    double before = 0;
    double way = 0;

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

    void Is(string got, string want, string what) => Test.Check(got == want, $"stage {stage}: {what} is '{got}', want '{want}'");

    string Line(string name) => lider.FocusFile().Lines().FirstOrNull(line => line.Contains($" {name}")) ?? "";
    List<CodeNumber> Numbers(string name) => LineValues.Of(Line(name), LineState.Code).Numbers;
    float Live(string path, string name) => LiderTest.TextIn(lider.Values(path), name).ToFloatOrNull() ?? -100;

    // What the object has is what stands in the text
    void Agrees(string path, string name, int first)
    {
        List<string> parts = ["X", "Y", "Z", "W"];
        for (var i = 0; i < Numbers(name).Count - first && i < 4; i++)
            Test.Near(Live(path, parts[i]), (float)Numbers(name)[first + i].Value, $"stage {stage}: {parts[i]} of {name}", 0.0001f);
    }

    void PressHandle(int nth, float along)
    {
        pressed = lider.HandlePx(nth, along);
        lider.MouseDown(pressed.X, pressed.Y);
        Test.Check(lider.Pulling(), $"stage {stage}: nothing is pulled at handle {nth}");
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
                // The code window alone fills its half of the display
                lider.Inspector().Shown = false;
                break;
            case 1:
                isDone = waited > 60;
                if (isDone)
                    lider.ClickText("At", "-0.40f");
                break;
            case 2:
                Is($"{lider.Opened() is { } at && at.Kind == ValueKind.Vector && at.Name == "At"}", "True", "that the vector is open");
                Is($"{lider.Spots().Where(spot => spot.Kind == SpotKind.Scale).Count}", "3", "the count of its scales");
                Lies("At", true);
                before = Numbers("At")[0].Value;
                PressHandle(0, 0.7f);
                Along(0, 40);
                break;
            case 3:
                way = Numbers("At")[0].Value - before;
                Test.Check(way > 0.2f, $"40 px of the arrow of x changed it by {way}");
                Is(Line("At"), $"    public Vec3 At = new Vec3({Numbers("At")[0].Text}, 0.56f, -0.40f);", "the line of the vector");
                Agrees($"{Boat}.At", "At", 0);
                lider.LetGo();
                before = Numbers("At")[0].Value;
                break;
            case 4:
                // Nobody looked where the arrow is now
                lider.MouseDown(pressed.X, pressed.Y);
                Is($"{lider.Pulling()}", "True", "that the arrow is there again");
                Along(0, 40);
                Test.Near((float)(Numbers("At")[0].Value - before), (float)way, $"stage {stage}: the second 40 px", 0.011f);
                Along(0, 4000);
                Test.Near((float)(Numbers("At")[0].Value - before), (float)way * 101, $"stage {stage}: 4040 px", 0.5f);
                lider.LetGo();
                break;
            case 5:
                Agrees($"{Boat}.At", "At", 0);
                lider.Press(Key.Z, KeyMods.Ctrl);
                lider.Press(Key.Z, KeyMods.Ctrl);
                Is(Line("At"), "    public Vec3 At = new Vec3(0.17f, 0.56f, -0.40f);", "the line after undo");
                var picture = lider.SpotPx(SpotKind.Picture, 0, 0.1f, 0.1f);
                lider.MouseMove(picture.X, picture.Y);
                PressHandle(1, 0.7f);
                lider.MouseWheel(1);
                Is(Line("At"), "    public Vec3 At = new Vec3(0.17f, 0.56f, -0.40f);", "the line after the wheel");
                Along(1, 40);
                Test.Near((float)Numbers("At")[1].Value, 0.56f + (float)way / 10, $"stage {stage}: 40 px with finer steps", 0.002f);
                Is($"{(lider.Opened() is { } finer ? finer.Dials[2].Finer : 0)}", "1", "what the wheel did to another number of the picture");
                lider.Press(Key.Escape);
                lider.LetGo();
                break;
            case 6:
                Agrees($"{Boat}.At", "At", 0);
                lider.Press(Key.Escape);
                lider.ClickText("Way", "1)");
                break;
            case 7:
                Is($"{lider.Opened() is { } turn && turn.Kind == ValueKind.Quaternion && turn.Name == "Way"}", "True", "that the quaternion is open");
                PressHandle(1, 0.2f);
                lider.Drag(0, 30);
                break;
            case 8:
                Turns();
                // On and on, straight
                for (var i = 0; i < 100; i++)
                    lider.Drag(0, 30);
                break;
            case 9:
                Turns();
                lider.LetGo();
                break;
            case 10:
                Turns();
                var there = lider.SpotPx(SpotKind.Before);
                lider.Click(there.X, there.Y);
                Is(Line("Way"), "    public Quat Way = new Quat(0, 0, 0, 1);", "the line after the press at what it was");
                break;
            case 11:
                Turns();
                lider.Press(Key.Escape);
                lider.ClickText("Heel", "0.25f");
                break;
            case 12:
                Is($"{lider.Opened() is { } heel && heel.Kind == ValueKind.Angle && heel.Dials.Count == 1}", "True", "that the angle is open");
                PressHandle(0, 0.25f);
                // Around with the ring, twice
                var from = lider.HandlePx(0, 0.25f);
                var length = 0.0f;
                for (var i = 1; i <= 128; i++)
                {
                    var next = lider.HandlePx(0, (0.25f + i / 64.0f) % 1);
                    lider.Drag(next.X - from.X, next.Y - from.Y);
                    length += (next - from).Length();
                    from = next;
                }
                Test.Near((float)Numbers("Heel")[3].Value - 0.25f, length / RadiusPx(), $"stage {stage}: twice around", 1);
                break;
            case 13:
                var angle = (float)Numbers("Heel")[3].Value;
                Test.Near(Live("game(Game).Heel", "Z"), Math.Sin(angle / 2), $"stage {stage}: the Z of the game", 0.001f);
                lider.LetGo();
                lider.Press(Key.Escape);
                lider.ClickText("Mast", "1.5f");
                break;
            case 14:
                Is($"{lider.Opened() is { } mast && mast.Kind == ValueKind.Number && mast.Name == "Mast.y"}", "True", "that only the pressed number of the mast is open");
                Is($"{lider.Spots().Count}", "2", "the count of what can be pressed");
                Lies("Mast", false);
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

    // Px of the display for a radian of a ring
    float RadiusPx() => (lider.SpotPx(SpotKind.Picture, 0, 1, 0).X - lider.SpotPx(SpotKind.Picture, 0, 0, 0).X) / PictureView.Px * SmallPicture.RingPx;

    // The mouse goes so many px along an arrow
    void Along(int axis, float px)
    {
        var way = (lider.HandlePx(axis, 1) - lider.HandlePx(axis, 0)).Normalize() * px;
        lider.Drag(way.X, way.Y);
    }

    // The object is turned as the text says, and that is a rotation
    void Turns()
    {
        Agrees($"{Boat}.Way", "Way", 0);
        var length = 0.0;
        foreach (var number in Numbers("Way"))
            length += number.Value * number.Value;
        Test.Near((float)length, 1, $"stage {stage}: the length of {Line("Way")}", 0.001f);
    }

    // The board is below the line of name or above it, and in the display
    void Lies(string name, bool isBelow)
    {
        var top = lider.SpotPx(SpotKind.Board, 0, 0, 0);
        var end = lider.SpotPx(SpotKind.Board, 0, 1, 1);
        var line = lider.TextPx($" {name} =", name).Y;
        Test.Check(top.X > 0 && top.Y > 0 && end.X < 1280 && end.Y < 720, $"stage {stage}: the board leaves the display: {top}, {end}");
        Test.Check(isBelow ? top.Y > line : end.Y < line, $"stage {stage}: the board {top}, {end} is on the wrong side of {name} at {line}");
    }
}
