// A change of the code does not bring back an app that has ended: not one that its state takes over, and not one that it can not follow, for which an app that runs starts over.
// App.Restart does, and the newest code runs then.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;
    string text = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        text = Io.LoadText("test/child/Child.cs").Text ?? "";
    }

    public void Frame(float dt)
    {
        frame += 1;
        var child = App.Use("child", "test/child/Child.csproj", "");
        switch (frame)
        {
            case 1: Look(child, dt, true, null, 0, 0); break;
            case 2: Look(child, dt, true, 1, 0, 0); break;
            case 3:
                Change(child, "Quit(1)", "Quit(2)");
                Look(child, dt, false, 1, 1, 0);
                break;
            case 4:
                text = text.Replace("= 1;/* more */", "= 1; public required int Height;");
                Change(child, "{ /* more */ }", "{ Height = 2 }");
                Look(child, dt, false, 1, 1, 0);
                break;
            case 5: Look(child, dt, false, 1, 1, 0); break;
            case 6:
                App.Restart(child);
                Look(child, dt, true, null, 1, 1);
                break;
            // It has asked for its end, and the change comes with its last frame
            case 7:
                Change(child, "int Height", "float Height");
                Look(child, dt, true, 2, 1, 1);
                break;
            case 8: Look(child, dt, false, 2, 1, 1); break;
            case 9:
                Change(child, "Quit(2)", "Quit(3)");
                App.Restart(child);
                Look(child, dt, true, null, 1, 2);
                break;
            case 10: Look(child, dt, true, 3, 1, 2); break;
            default:
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    void Change(AppRef child, string from, string to)
    {
        text = text.Replace(from, to);
        App.Edit(child, "Child.cs", text);
    }

    // App.Save takes the change of an app that has ended, whose Step does nothing. No start over was for a change, so there is no note of one
    void Look(AppRef child, float dt, bool runs, int? code, int reloads, int restarts)
    {
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        if (frame > 1) _ = App.Save(child, 0);
        var ran = App.Step(child, target, dt, new StepInput { });
        var status = App.Status(child);
        var got = $"{ran}, exit code {status.ExitCode ?? -1}, {status.Reloads} reloads, {status.Restarts} restarts, {status.ReloadNotes.Count} notes";
        var want = $"{runs}, exit code {code ?? -1}, {reloads} reloads, {restarts} restarts, 0 notes";
        Console.WriteLine($"{frame}: {got}");
        if (got == want && status.Running == (code == null)) return;
        Console.WriteLine($"FAIL frame {frame}: want {want}");
        failed = true;
    }
}
