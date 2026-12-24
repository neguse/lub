// Opens a .csproj with App.Use and edits it as an editor does.
// A save on the disk and a text given with App.Edit both go into the running app at its next Step, which keeps what it has counted.
// A text that does not build is told by App.Status, and the app goes on as it was.
// A second app of the same project sees its own text, and takes a state that the first one had before its code changed.
using Lub;

// What the app has drawn: the color says which code ran, blue how many frames it has counted.
record struct Seen(int Red, int Green, int Frames);

class Game : IGame
{
    const string Project = "test/child/Child.csproj";
    const string Source = "test/child/Child.cs";
    const string Red = "new Color(1, 0, ";
    const string Green = "new Color(0, 1, ";
    const string Yellow = "new Color(1, 1, ";

    int frame = 0;
    int looks = 0;
    bool failed = false;
    string text = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64, ReadbackFixedLatency = true });
        text = Io.LoadText(Source).Text ?? "";
    }

    public void Frame(float dt)
    {
        frame += 1;
        var saved = App.Use("saved", Project, "");
        var edited = App.Use("edited", Project, "Child");
        switch (frame)
        {
            case 5: Expect("the disk", Io.SaveText(Source, text.Replace(Red, Green)) ?? "", ""); break;
            case 10: App.Edit(edited, "Child.cs", text.Replace(Red, Yellow)); break;
            case 15: App.Edit(edited, "Child.cs", text.Replace("frame += 1", "frame += oops")); break;
            // An error is told once nothing else has changed for a while
            case 19: Wait(0.2f); break;
            case 20: App.Edit(edited, "Child.cs", null); break;
            case 25: Expect("save", App.Save(saved, 1) ?? "", ""); break;
            case 27: App.Edit(edited, "Child.cs", text.Replace(Red, Yellow).Replace("int frame = 0;", "int frame = 0;\n    int other = 7;")); break;
            case 30: Expect("load", App.Load(edited, 1) ?? "", ""); break;
            case 35: App.Restart(saved); break;
            default: break;
        }
        Step(saved, "saved", dt);
        Step(edited, "edited", dt);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (Gfx.TakeRead("saved") is { } ofSaved) Look(ofSaved, true);
        if (Gfx.TakeRead("edited") is { } ofEdited) Look(ofEdited, false);
        Follow(App.Status(saved), App.Status(edited));
        if (frame != 45) return;
        // A picture asked for in frame N comes in frame N+2, so the last two of both apps are still on their way
        if (looks != 2 * 43) Fail($"{looks} pictures came");
        if (!failed) Console.WriteLine("PASS");
        App.Quit(failed ? 1 : 0);
    }

    void Step(AppRef app, string key, float dt)
    {
        var target = Gfx.UseTextureEmpty(key, 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        if (!App.Step(app, target, dt, new StepInput { }) && frame != 0) Fail($"{key} did not step");
        Gfx.RequestRead(key, target, frame);
    }

    void Look(TextureRead read, bool isSaved)
    {
        looks += 1;
        var seen = new Seen(read.Pixels.At(0), read.Pixels.At(1), read.Pixels.At(2));
        var at = read.Id;
        var want = isSaved
            ? new Seen(at < 5 ? 255 : 0, at < 5 ? 0 : 255, at <= 35 ? at : at - 35)
            : new Seen(at < 5 || (at >= 10 && at < 20) || at >= 27 ? 255 : 0, at < 5 ? 0 : 255, at < 30 ? at : at - 5);
        if (seen != want) Fail($"frame {at} of the {(isSaved ? "saved" : "edited")} app: {seen}, not {want}");
    }

    void Follow(AppStatus saved, AppStatus edited)
    {
        Expect($"the restarts in frame {frame}", $"{saved.Restarts} {edited.Restarts}", frame < 35 ? "0 0" : "1 0");
        if (frame == 9) Expect("the reloads after a save", $"{saved.Reloads} {edited.Reloads}", "1 1");
        if (frame == 14) Expect("the reloads after an edit", $"{saved.Reloads} {edited.Reloads}", "1 2");
        if (frame == 19) Expect("the error", edited.BuildErrors.Select(error => $"{error}").Join(" "), "BuildError { Path = Child.cs, Line = 12, Column = 18, Text = there is no oops here }");
        if (frame > 20) Expect("no error", $"{saved.BuildErrors.Count} {edited.BuildErrors.Count}", "0 0");
    }

    static void Wait(float seconds)
    {
        var end = Sys.Seconds() + seconds;
        while (Sys.Seconds() < end) { }
    }

    void Expect(string what, string got, string want)
    {
        if (got != want) Fail($"{what}: {got}, not {want}");
    }

    void Fail(string message)
    {
        Console.WriteLine($"FAIL {message}");
        failed = true;
    }
}
